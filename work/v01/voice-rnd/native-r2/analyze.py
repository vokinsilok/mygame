"""Сводит raw RTP/PCM измерения, сохраняя границы transport oracle."""
from __future__ import annotations
import json,sys,collections
from pathlib import Path
ROOT=Path(__file__).resolve().parent

def rows(path: Path):
    with path.open() as f:
        for line in f:
            if line.strip():yield json.loads(line)

def main() -> None:
    evidence=Path(sys.argv[1]) if len(sys.argv)>1 else ROOT/'evidence'
    result=json.loads((evidence/'results.json').read_text());events=list(rows(evidence/'controller-events.jsonl'))
    packet_samples=[];candidate_addresses=set();candidate_pairs=[];selected_endpoints=set();session_rows=0
    for identity in ['A','B','C']:
        path=evidence/'peers'/identity/'stats.jsonl'
        for row in rows(path):
            if 'subscriber_stats' not in row:continue
            session_rows+=1
            candidates={}
            for data in row['subscriber_stats']:
                for name in ['local_candidate','remote_candidate']:
                    if name in data:
                        c=data[name];candidates[c['rtc']['id']]=c['candidate']
            for data in row['subscriber_stats']:
                for name in ['local_candidate','remote_candidate']:
                    c=data.get(name)
                    if c:
                        candidate=c.get('candidate',c)
                        address=candidate.get('address',candidate.get('ip',''))
                        if address:candidate_addresses.add(str(address))
                if 'candidate_pair' in data:
                    pair=data['candidate_pair'].get('candidate_pair',{})
                    if pair.get('nominated'):
                        local=candidates.get(pair.get('local_candidate_id'),{});remote=candidates.get(pair.get('remote_candidate_id'),{})
                        selected_endpoints.add((local.get('address',''),remote.get('address',''),remote.get('port',0)))
                        candidate_pairs.append({'identity':identity,'phase':row['phase'],'generation':row['generation'],'pair':pair,'local':local,'remote':remote})
                if 'inbound_rtp' not in data:continue
                inbound=data['inbound_rtp'];meta=inbound.get('inbound',{});rtc=inbound.get('rtc',{});recv=inbound.get('received',{})
                last=meta.get('last_packet_received_timestamp');ts=rtc.get('timestamp');lastmono=None
                if last and ts:lastmono=row['monotonic_ns']-int((int(ts)/1000-float(last))*1e6)
                packet_samples.append({'identity':identity,'phase':row['phase'],'generation':row['generation'],'sid':meta.get('track_identifier'),'monotonic_ns':row['monotonic_ns'],'last_packet_monotonic_approx_ns':lastmono,'packets':int(recv.get('packets_received',0)),'bytes':int(meta.get('bytes_received',0)),'ssrc':inbound.get('stream',{}).get('ssrc')})
    cutoffs=[]
    for stage in result['results']:
        if not stage['phase'].startswith('S4-'):continue
        action=stage['action'];ack=action['t_ack'];request=action['t_request'];phase=stage['phase'];receiver='B'
        before=stage['before'][receiver]['result']['counts'];after=stage['after'][receiver]['result']['counts']
        for sid,old in before.items():
            if old['publisher']!='A':continue
            samples=[s for s in packet_samples if s['identity']==receiver and s['phase']==phase and s['sid']==sid]
            last=max((s['last_packet_monotonic_approx_ns'] for s in samples if s['last_packet_monotonic_approx_ns']),default=None)
            stable=[s for s in samples if s['monotonic_ns']>=ack+500_000_000]
            growth=(max(s['packets'] for s in stable)-min(s['packets'] for s in stable)) if stable else None
            bytes_growth=(max(s['bytes'] for s in stable)-min(s['bytes'] for s in stable)) if stable else None
            lastpcm=after.get(sid,{}).get('last_match_ns');last_any_pcm=after.get(sid,{}).get('last_pcm_ns')
            cutoffs.append({'phase':phase,'publisher':'A','receiver':'B','sid':sid,'api_request_ack_ms':(ack-request)/1e6,'last_rtp_after_request_ms':(last-request)/1e6 if last else None,'last_rtp_after_ack_ms':(last-ack)/1e6 if last else None,'last_matching_pcm_after_ack_ms':(lastpcm-ack)/1e6 if lastpcm else None,'last_decoder_frame_after_ack_ms':(last_any_pcm-ack)/1e6 if last_any_pcm else None,'packet_growth_after_500ms':growth,'byte_growth_after_500ms':bytes_growth,'subscriber_samples':len(samples),'sample_resolution_ms':100,'note':'Отрицательное значение означает последний наблюдавшийся пакет до запроса; не точный cutoff SFU.'})
    negatives=[]
    for identity,phase in [('C','S2'),('A','S1b-revoke-before-admin'),('B','S1b-revoke-before-admin')]:
        samples=[s for s in packet_samples if s['identity']==identity and s['phase']==phase]
        by_sid=collections.defaultdict(list)
        for s in samples:by_sid[s['sid']].append(s)
        # Окно начинается после API ack +500ms для соответствующего permission revoke.
        api=[e for e in events if e['event']=='api' and e['phase']=='S1b-revoke-before-admin' and e.get('method')=='UpdateParticipant' and e.get('request',{}).get('identity')==identity]
        threshold=api[-1]['t_ack']+500_000_000 if api else 0
        growth={sid:{'packets':max(x['packets'] for x in v if x['monotonic_ns']>threshold)-min(x['packets'] for x in v if x['monotonic_ns']>threshold),'bytes':max(x['bytes'] for x in v if x['monotonic_ns']>threshold)-min(x['bytes'] for x in v if x['monotonic_ns']>threshold)} for sid,v in by_sid.items() if any(x['monotonic_ns']>threshold for x in v)}
        negatives.append({'identity':identity,'phase':phase,'inbound_samples':len(samples),'growth_after_revoke_window':growth})
    summary={'run_id':result['run_id'],'session_stats_rows':session_rows,'subscriber_inbound_samples':len(packet_samples),'candidate_addresses':sorted(candidate_addresses),'selected_endpoints':sorted(selected_endpoints),'revoke_cutoffs':cutoffs,'deny_windows':negatives,'stages':[{'phase':s['phase'],'positive_pcm':s.get('positive_pcm'),'h1_functional_positive':s.get('h1_functional_positive'),'resubscribe_recovered_pcm':s.get('resubscribe_recovered_pcm')} for s in result['results']]}
    (evidence/'analysis.json').write_text(json.dumps(summary,indent=2)+'\n');(evidence/'rtp-samples.jsonl').write_text(''.join(json.dumps(x)+'\n' for x in packet_samples));(evidence/'selected-candidate-pairs.json').write_text(json.dumps(candidate_pairs,indent=2)+'\n')
    print(json.dumps(summary,indent=2))
if __name__=='__main__':main()
