"""Synthetic PCM peer; команды поступают по pipe, токены не журналируются."""
from __future__ import annotations
import asyncio,contextlib,json,math,sys,time
from pathlib import Path
import numpy as np
from google.protobuf.json_format import MessageToDict
from livekit import rtc
ROOT=Path(__file__).resolve().parent
FREQUENCIES={'A':440,'B':700,'C':1100}

class Peer:
    def __init__(self,identity: str) -> None:
        self.identity=identity;self.phase='init';self.room=None;self.source=None
        self.tasks:set[asyncio.Task]=set();self.streams=[];self.tracks={};self.counts={};self.pub=None
        self.output=ROOT/'evidence/peers'/identity;self.output.mkdir(parents=True,exist_ok=True)
        self.events=(self.output/'events.jsonl').open('a');self.stats=(self.output/'stats.jsonl').open('a')
        self.generation=0;self.stats_task=None
    def emit(self,event: str,**fields) -> None:
        data={'event':event,'identity':self.identity,'phase':self.phase,'generation':self.generation,'monotonic_ns':time.monotonic_ns(),**fields}
        self.events.write(json.dumps(data)+'\n');self.events.flush();print(json.dumps(data),flush=True)
    def spawn(self,coro) -> None:
        task=asyncio.create_task(coro);self.tasks.add(task);task.add_done_callback(self.tasks.discard)
    async def receive(self,track,publication,participant) -> None:
        sid=publication.sid;self.tracks[sid]=track
        stream=rtc.AudioStream(track,sample_rate=48000,num_channels=1,capacity=50,frame_size_ms=20);self.streams.append(stream)
        path=self.output/f'{self.generation}-{participant.identity}-{sid}.s16le'
        with path.open('wb') as output:
            async for item in stream:
                f=item.frame;raw=bytes(f.data);output.write(raw);samples=np.frombuffer(raw,dtype=np.int16).astype(float)/32768
                t=np.arange(len(samples))/f.sample_rate
                amps={who:float(2*abs(np.dot(samples,np.exp(-2j*np.pi*freq*t)))/max(1,len(samples))) for who,freq in FREQUENCIES.items()}
                maximum=max(amps,key=amps.get);matched=maximum if amps[maximum]>0.025 else None
                c=self.counts.setdefault(sid,{'publisher':participant.identity,'frames':0,'matches':0,'last_pcm_ns':None,'last_match_ns':None})
                c['frames']+=1;c['last_pcm_ns']=time.monotonic_ns()
                if matched==participant.identity:c['matches']+=1;c['last_match_ns']=time.monotonic_ns()
                if c['frames']%10==0:self.emit('pcm',sid=sid,publisher=participant.identity,frames=c['frames'],matches=c['matches'],amplitudes=amps,match=matched,rms=float(np.sqrt(np.mean(samples*samples))))
    async def publish(self) -> None:
        self.source=rtc.AudioSource(48000,1,queue_size_ms=100)
        track=rtc.LocalAudioTrack.create_audio_track('synthetic-'+self.identity,self.source)
        options=rtc.TrackPublishOptions(dtx=False,red=False,source=rtc.TrackSource.SOURCE_MICROPHONE)
        options.audio_encoding.max_bitrate=32000
        self.pub=await self.room.local_participant.publish_track(track,options);self.local_track=track
        self.emit('published',sid=self.pub.sid)
        self.spawn(self.transmit())
    async def transmit(self) -> None:
        index=0;start=time.monotonic();seed={'A':1,'B':2,'C':3}[self.identity]
        rng=np.random.default_rng(seed);envelope=rng.integers(0,2,31);freq=FREQUENCIES[self.identity]
        while True:
            symbol=int((index*960/48000)/0.1)%31;amplitude=0.2 if envelope[symbol] else 0.1
            t=(np.arange(960)+index*960)/48000;data=(amplitude*np.sin(2*np.pi*freq*t)*32767).astype(np.int16).tobytes()
            await self.source.capture_frame(rtc.AudioFrame(data,48000,1,960))
            if index%50==0:self.emit('source_block',sequence=index,frequency=freq,envelope_symbol=symbol,amplitude=amplitude)
            index+=1;await asyncio.sleep(max(0,start+index*.02-time.monotonic()))
    async def collect_stats(self) -> None:
        while True:
            if self.room and self.room.isconnected():
                try:
                    session=await asyncio.wait_for(self.room.get_rtc_stats(),2)
                    row={'phase':self.phase,'generation':self.generation,'identity':self.identity,'monotonic_ns':time.monotonic_ns(),'publisher_stats':[MessageToDict(x,preserving_proto_field_name=True) for x in session.publisher_stats],'subscriber_stats':[MessageToDict(x,preserving_proto_field_name=True) for x in session.subscriber_stats]}
                    self.stats.write(json.dumps(row)+'\n');self.stats.flush()
                except Exception as exc:self.emit('session_stats_error',error_type=type(exc).__name__,message=str(exc)[:200])
            for sid,track in list(self.tracks.items()):
                try:
                    raw=await asyncio.wait_for(track.get_stats(),2)
                    self.stats.write(json.dumps({'phase':self.phase,'generation':self.generation,'sid':sid,'identity':self.identity,'monotonic_ns':time.monotonic_ns(),'stats':[MessageToDict(x,preserving_proto_field_name=True) for x in raw]})+'\n');self.stats.flush()
                except Exception as exc:self.emit('stats_error',sid=sid,error_type=type(exc).__name__,message=str(exc)[:200])
            await asyncio.sleep(.1)
    async def close_room(self) -> None:
        for task in list(self.tasks):task.cancel()
        if self.tasks:await asyncio.gather(*list(self.tasks),return_exceptions=True)
        for stream in self.streams:
            with contextlib.suppress(Exception):await asyncio.wait_for(stream.aclose(),2)
        self.streams=[]
        if self.source:
            with contextlib.suppress(Exception):await self.source.aclose()
        if self.room:
            with contextlib.suppress(Exception):await asyncio.wait_for(self.room.disconnect(),5)
        self.room=None;self.source=None;self.tracks={};self.counts={};self.pub=None
    async def command(self,cmd: dict) -> dict:
        operation=cmd['op']
        if operation=='connect':
            await self.close_room();self.generation+=1;self.room=rtc.Room()
            @self.room.on('track_subscribed')
            def subscribed(track,publication,participant):
                self.emit('subscribed',sid=publication.sid,publisher=participant.identity);self.spawn(self.receive(track,publication,participant))
            @self.room.on('track_unsubscribed')
            def unsubscribed(track,publication,participant):self.emit('unsubscribed',sid=publication.sid,publisher=participant.identity)
            @self.room.on('disconnected')
            def disconnected(*args):self.emit('disconnected',reason=str(args))
            options=rtc.RoomOptions(auto_subscribe=cmd.get('auto_subscribe',True),rtc_config=rtc.RtcConfiguration(ice_servers=[rtc.IceServer(urls=['stun:127.0.0.1:9'])]))
            await asyncio.wait_for(self.room.connect('ws://127.0.0.1:19780',cmd['token'],options=options),10)
            if cmd.get('publish',True):await self.publish()
            self.spawn(self.collect_stats());return {'identity_actual':self.room.local_participant.identity,'sid':self.pub.sid if self.pub else None}
        if operation=='phase':self.phase=cmd['name'];return {}
        if operation=='subscribe':
            requested=[]
            if self.room:
                for part in self.room.remote_participants.values():
                    for pub in part.track_publications.values():
                        if not cmd.get('sids') or pub.sid in cmd['sids']:pub.set_subscribed(True);requested.append(pub.sid)
            self.emit('subscribe_request',sids=requested);return {'requested':requested}
        if operation=='metadata':
            await asyncio.wait_for(self.room.local_participant.set_metadata(json.dumps({'position':[0,0,0],'identity':'A','server_id':'v01-isolation'})),3);return {}
        if operation=='summary':return {'counts':self.counts,'track_handles':list(self.tracks),'connected':self.room is not None,'local_identity':self.room.local_participant.identity if self.room else None}
        if operation=='disconnect':await self.close_room();return {}
        if operation=='shutdown':await self.close_room();return {'shutdown':True}
        raise ValueError('UNKNOWN_OPERATION')

async def main() -> None:
    peer=Peer(sys.argv[1]);loop=asyncio.get_running_loop();reader=asyncio.StreamReader();protocol=asyncio.StreamReaderProtocol(reader);await loop.connect_read_pipe(lambda:protocol,sys.stdin)
    try:
        while line:=await reader.readline():
            cmd=json.loads(line)
            try:result=await peer.command(cmd);peer.emit('reply',id=cmd['id'],ok=True,result=result)
            except Exception as exc:peer.emit('reply',id=cmd['id'],ok=False,error_type=type(exc).__name__,message=str(exc)[:300])
            if cmd['op']=='shutdown':break
    finally:await peer.close_room();peer.events.close();peer.stats.close()
if __name__=='__main__':asyncio.run(main())
