"""Sanitized V12-only observer; never copies or replaces NativeClient policy."""
import json
import math
import os
import re
import time


def instrument(base, native):
    class Stdout:
        def __init__(self, source, owner): self.source, self.owner = source, owner
        def __getattr__(self, name): return getattr(self.source, name)
        async def readline(self):
            self.owner.read_wait = True
            try: line = await self.source.readline()
            finally: self.owner.read_wait = False
            self.owner.observe(line)
            return line

    class Recorded(base):
        def __init__(self, *args, **kwargs):
            super().__init__(*args, **kwargs)
            self.origin = time.monotonic();self.pending_http = None;self.read_wait = False
            self.first_pong = self.last_observed_pong = None;self.first_stdout = False
            self.events = [];self.dropped = 0;self.write_failed = False;self.seen = set()
            self.counts = {k:0 for k in ('lines','logs','malformed','invalid_nonce','unknown_kind','ping','pong','catalog','select')}
            self.path = self.directory/'bootstrap-diagnostics.json'
            fd = os.open(self.path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
            with os.fdopen(fd,'wb') as stream: stream.write(b'{}');stream.flush()
            self.emit('constructor',self.state())

        def state(self):
            age = time.monotonic()-self.last_pong
            return {'pongs':int(self.metrics.get('pongs',0)),'last_pong_age_s':round(age,6) if math.isfinite(age) else None,
                    'proc':'absent' if self.proc is None else 'running' if self.proc.returncode is None else 'exited',
                    'returncode':None if self.proc is None else self.proc.returncode,'lease_present':self.lease is not None,
                    'token_present':self.token is not None,'reader_done':None if self.reader is None else self.reader.done(),
                    'http_pending':self.pending_http,'stdout_awaiting':self.read_wait,'stopping':self.stopping,
                    'error_present':self.error is not None,'lease_cleanup_confirmed':self.metrics.get('lease_cleanup_confirmed') is True,
                    'cleanup_error':self.metrics.get('cleanup_error') is True,'logout_error':self.metrics.get('logout_error') is True,
                    'native_exit_code':self.metrics.get('native_exit_code'),'lines':self.counts['lines'],'logs':self.counts['logs'],
                    'malformed':self.counts['malformed'],'valid_kind_counts':{k:self.counts[k] for k in ('ping','pong','catalog','select')},
                    'first_pong':self.first_pong,'last_pong':self.last_observed_pong}

        def persist(self):
            doc={'purpose':'devgame-s3-bootstrap-sanitized-v1','events':self.events,'counts':self.counts,
                 'first_pong':self.first_pong,'last_pong':self.last_observed_pong,'dropped_events':self.dropped,'write_failed':self.write_failed}
            while len((json.dumps(doc,separators=(',',':'),allow_nan=False)+'\n').encode())>16384 and len(self.events)>4:
                del self.events[2];self.dropped+=1;doc['dropped_events']=self.dropped
            if len((json.dumps(doc,separators=(',',':'),allow_nan=False)+'\n').encode())>16384:
                doc={'purpose':'devgame-s3-bootstrap-sanitized-v1','truncated':True,'error':'DIAGNOSTIC_16K_LIMIT'}
            try: native.write_private(self.path,doc)
            except (OSError,ValueError,TypeError): self.write_failed=True

        def emit(self, phase, fields=None, terminal=False):
            limit = 128 if terminal else 126
            if len(self.events)<limit:
                self.events.append({'phase':phase,'mono_s':round(time.monotonic(),6),'since_constructor_s':round(time.monotonic()-self.origin,6),
                                    'unix_s':round(time.time(),3),**(fields or {})})
            else: self.dropped+=1
            self.persist()

        @staticmethod
        def exception_type(error):
            name=type(error).__name__
            return name if re.fullmatch(r'[A-Za-z_][A-Za-z0-9_]{0,63}',name) else 'OtherError'

        def observe(self, line):
            if not line: return
            self.counts['lines']+=1
            if not self.first_stdout: self.first_stdout=True;self.emit('first_stdout')
            if not line.startswith(b'{'): self.counts['logs']+=1;return
            if len(line)>native.LIMIT: self.counts['malformed']+=1;return
            try: packet=json.loads(line,object_pairs_hook=native.unique)
            except (ValueError,UnicodeError): self.counts['malformed']+=1;return
            if type(packet) is not dict: self.counts['malformed']+=1;return
            if packet.get('nonce')!=self.nonce: self.counts['invalid_nonce']+=1;return
            kind=packet.get('kind')
            if kind not in ('ping','pong','catalog','select'): self.counts['unknown_kind']+=1;return
            self.counts[kind]+=1
            if kind=='pong':
                stamp={'mono_s':round(time.monotonic(),6),'unix_s':round(time.time(),3)}
                if self.first_pong is None: self.first_pong=stamp
                self.last_observed_pong=stamp
            if kind not in self.seen: self.seen.add(kind);self.emit('first_valid_'+kind)

        async def start(self):
            self.emit('start')
            try: result=await super().start()
            except BaseException as error: self.emit('start_end',{'outcome':'error','exception_type':self.exception_type(error)});raise
            self.emit('start_end',{'outcome':'ok'});return result

        async def read(self):
            self.emit('spawn_observed_at_reader_entry')
            original=self.proc.stdout;self.proc.stdout=Stdout(original,self)
            try: return await super().read()
            finally: self.emit('reader_end',self.state())

        async def http(self, path, body=None):
            allowed=path in ('login','catalog','sessions/current','sessions/issue','sessions/revoke','logout')
            prior=self.pending_http
            if allowed: self.pending_http=path;self.emit('http_start',{'path':path})
            try: result=await super().http(path,body)
            except BaseException as error:
                if allowed: self.emit('http_end',{'path':path,'outcome':'error','exception_type':self.exception_type(error)})
                raise
            else:
                if allowed: self.emit('http_end',{'path':path,'outcome':'ok'})
                return result
            finally: self.pending_http=prior

        async def send(self, **packet):
            result=await super().send(**packet)
            phase={'bootstrap':'bootstrap_sent','catalog':'catalog_reply_sent','admission':'admission_sent'}.get(packet.get('kind'))
            if phase: self.emit(phase)
            return result

        async def stop(self):
            self.emit('pre_stop',self.state(),terminal=True)
            try: return await super().stop()
            finally: self.emit('final_cleanup',self.state(),terminal=True)

    return Recorded
