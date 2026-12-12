from pathlib import Path
import hashlib,json,difflib
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
changes=[]
def clone(old,name,replacements):
    source=R/old;before=source.read_text();after=before
    for a,b in replacements:
        assert after.count(a)==1,(name,a[:80]);after=after.replace(a,b)
    inverse=after
    for a,b in reversed(replacements):
        assert inverse.count(b)==1;inverse=inverse.replace(b,a)
    assert inverse==before
    out=D/name
    with out.open('x') as f:f.write(after)
    changes.append({'old':str(source),'old_sha256':sha(source),'new':str(out),'new_sha256':sha(out),'literal_replacements':[{'before':a,'after':b} for a,b in replacements],'inverse_byte_exact':True})
    return out
old="""                current = await self.http('sessions/current')
                self.metrics['lease_cleanup_confirmed'] = not current or current.get('state') == 'stopped'"""
new="""                # Revocation is asynchronous: confirm only this lease, with bounded reads.
                deadline = time.monotonic() + 5
                self.metrics['lease_cleanup_checks'] = 0
                while time.monotonic() < deadline and self.metrics['lease_cleanup_checks'] < 5:
                    remaining = deadline - time.monotonic()
                    current = await asyncio.wait_for(self.http('sessions/current'), remaining)
                    self.metrics['lease_cleanup_checks'] += 1
                    if current is None:
                        self.metrics['lease_cleanup_confirmed'] = True
                        break
                    if any(current.get(key) != self.lease[key]
                           for key in ('account_id', 'server_id', 'session_id', 'generation')):
                        self.metrics['lease_cleanup_identity_mismatch'] = True
                        break
                    if current.get('state') == 'stopped':
                        self.metrics['lease_cleanup_confirmed'] = True
                        break
                    remaining = deadline - time.monotonic()
                    if remaining > 0:
                        await asyncio.sleep(min(1, remaining))
                if not self.metrics['lease_cleanup_confirmed']:
                    self.metrics['lease_cleanup_unconfirmed'] = True"""
sdk=clone('work/s3-t3-load/worker-bounded-v9-staged/gameplay-probe-workers1.py','gameplay-probe-lease-confirmation.py',[(old,new)])
driver=clone('work/s3-t3-load/world-view-busy-v11-staged/load-clients-world-view-busy-v11.py','load-clients-lease-confirmation-v12.py',[
 ('work/s3-t3-load/worker-bounded-v9-staged/gameplay-probe-workers1.py',str(sdk.relative_to(R))),
 ("TRAFFIC_PROFILE = 'perimeter14-fifo-storage-v11-head-wake-wait-refresh-cleanup-parking-resource-audit-busy-retry-start-clock-workers-client1-server2-host-receipt-clock-exact-world-view-retry'", "TRAFFIC_PROFILE = 'perimeter14-fifo-storage-v12-head-wake-wait-refresh-cleanup-parking-resource-audit-busy-retry-start-clock-workers-client1-server2-host-receipt-clock-exact-world-view-retry-lease-confirmation'")])
wrapper=clone('work/s3-t3-load/precision-posture-staged/Root-native-bootstrap30-both-bounds.py','Root-native-bootstrap30-bounds-lease-confirmation.py',[
 ("e=module('return0_existing_economy',ROOT/'tools/s3/economic-route.py');n=e.native", "e=module('return0_existing_economy',ROOT/'tools/s3/economic-route.py');n=e.native\ncleanup=module('bounded_lease_confirmation',ROOT/'"+str(sdk.relative_to(R))+"')\nneed(sha(ROOT/'"+str(sdk.relative_to(R))+"')=='"+sha(sdk)+"','PINNED_BOUNDED_LEASE_CONFIRMATION')\nn.NativeClient.stop=cleanup.NativeClient.stop")])
with (D/'changes.json').open('x') as f:json.dump(changes,f,ensure_ascii=False,indent=2);f.write('\n')
manifest={'purpose':'BOUNDED_SAME_LEASE_CONFIRMATION_V12','status':'SOURCE_ONLY_REVIEW_PENDING','execution_ready':False,'files':{p.name:sha(p) for p in (sdk,driver,wrapper,D/'changes.json')},'one_revoke_then_readonly_current_max_checks':5,'total_confirmation_seconds':5,'poll_interval_seconds':1,'all_four_lease_identity_fields_required':True,'existing_stop28_http5_and_native_shutdown_unchanged':True,'traffic_or_game_freeze_changed':False,'actor14_false_ack_retained':True}
with (D/'manifest.json').open('x') as f:json.dump(manifest,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'manifest_sha256':sha(D/'manifest.json'),'files':manifest['files']}))
