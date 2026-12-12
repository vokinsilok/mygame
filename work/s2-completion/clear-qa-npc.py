#!/usr/bin/env python3
"""Подготовка isolated QA: обычная стрельба существующего medic driver; не нагрузка/не прогресс владельца."""
import asyncio, importlib.util, json, pathlib, secrets, sys, time, types
ROOT=pathlib.Path('/Users/vokinsilok/DevGame')
def module(name,path):
 s=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(s);s.loader.exec_module(m);return m
fault=module('npc_fault',ROOT/'tools/s2/fault-comms.py'); load=fault.load
lifecycle=module('npc_lifecycle',ROOT/'tools/s2/lifecycle-probe.py'); isolated=lifecycle.isolated
class Actor(lifecycle.AuditedClient,load.Client):
 async def http(self,path,body=None):
  result=await super().http(path,body)
  if path=='login' and result.get('account_id')!=self.args.created_accounts[self.index]:raise ValueError('ACTOR_ACCOUNT_ID')
  if path=='catalog':
   servers=result.get('servers',[])
   if len(servers)!=1 or servers[0].get('server_id')!=self.args.server_id:raise ValueError('ACTOR_WORLD_ID')
  return result
class Peer(fault.ProbeClient):
 async def http(self,path,body=None):
  result=await super().http(path,body)
  if path=='login' and result.get('account_id')!=self.args.created_accounts[self.index]:raise ValueError('PEER_ACCOUNT_ID')
  if path=='catalog':
   servers=result.get('servers',[])
   if len(servers)!=1 or servers[0].get('server_id')!=self.args.server_id:raise ValueError('PEER_WORLD_ID')
  return result
async def main():
 values=isolated.load('completion-20261030-r1'); base=isolated.run_path('completion-20261030-r1')
 p=base/('npc-preparation-'+secrets.token_hex(6));isolated.private_directory(p,True)
 args=types.SimpleNamespace(private=str(p),common='http://127.0.0.1:5180',client=str(ROOT/'apps/unity/DevGame/Builds/S1/macOS/DevGameS1.app/Contents/MacOS/DevGameS2'),marker=secrets.token_hex(12),timeout=180,phases=None,scenario=None,reuse_private=True,headless=True)
 result={'purpose':'ordinary_isolated_npc_preparation','test_only':True,'passed':False,'failure':None,'clients':[]}
 args.run='completion-20261030-r1';args.server_id=values['server'];args.fixture_dll=ROOT/'tests/s2/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll';args.created_accounts=[]
 run=fault.Run(args); actor=None; beginning=time.monotonic();seeded=[]
 try:
  await asyncio.to_thread(lifecycle.gameplay.owned_common_preflight,values)
  for i in range(2):
   record={'login':'s2_'+secrets.token_hex(10),'password':secrets.token_urlsafe(32)};record['email']=record['login']+'@invalid'
   fault.write_private(p/f'client-{i:02}.json',record)
   account=(await asyncio.to_thread(load.api,args.common,'accounts',None,record))['account_id'];args.created_accounts.append(account)
   seed,_=await lifecycle.gameplay.fixture(args,'seed',account,kind='fresh',position=(-4+1.5*i,.03,6.1));seeded.append(seed['after'])
  peer=Peer(args,0,p);run.clients.append(peer);await peer.start()
  await run.wait(lambda:peer.latest.get('ready') is True and peer.latest.get('connected') is True,45,'PEER_ADMISSION')
  if not peer.latest.get('owner_public_id') or peer.latest.get('life')!=0:raise ValueError('PEER_OWNER_PROJECTION')
  online_deadline=time.monotonic()+12
  while time.monotonic()<online_deadline:
   run.guard_clients();catalog=(await peer.http('catalog'))['servers']
   if len(catalog)==1 and catalog[0].get('online')==1:break
   await peer.send(kind='ping');await asyncio.sleep(.2)
  else:raise ValueError('SINGLE_PEER_CATALOG_HEARTBEAT_UNOBSERVED')
  args.scenario='gui-rescue';args.peer_public_id=peer.latest['owner_public_id'];args.scenario_control=str(p/'scenario.json')
  fault.write_private(pathlib.Path(args.scenario_control),{'phase':'rendezvous'})
  actor=Actor(args,1,p);await actor.start()
  until=time.monotonic()+120
  initial=None; latest=None
  while time.monotonic()<until:
   run.guard_clients()
   if actor.proc.returncode is not None or actor.reader.done() or actor.metrics['errors']:raise ValueError('ACTOR_ERROR')
   latest=getattr(actor,'latest',{})
   if latest and time.monotonic()-actor.sample_time>3:raise ValueError('ACTOR_STALE')
   if latest and latest.get('connected') and latest.get('avatar_ready') and latest.get('streaming_ready') and latest.get('owner_public_id') and latest.get('chest_health',-1)>=0 and latest.get('chest_bleeding',-1)>=0:
    if latest.get('life')!=0:raise ValueError('ACTOR_LIFE_CHANGED')
    if initial is None:initial={k:latest.get(k) for k in ('mutant_health','scenario_shots','loaded_ammo','money')}
    if latest.get('mutant_ready') and latest.get('mutant_health')==0:
     if latest.get('rescue_step',0)!=0 or latest.get('money')!=500:raise ValueError('LATE_PREPARATION_STOP')
     result['observed']={k:latest.get(k) for k in ('mutant_ready','mutant_health','scenario_shots','shots','loaded_ammo','money','life','rescue_stage','rescue_step')};break
   await actor.send(kind='ping');await peer.send(kind='ping');await asyncio.sleep(.1)
  else:raise ValueError('NPC_KILL_UNOBSERVED')
  result['initial']=initial
 except Exception as e:result['failure']=str(e) if isinstance(e,ValueError) else type(e).__name__
 finally:
  if actor:
   try:await actor.stop()
   except Exception:result['failure']=result['failure'] or 'ACTOR_CLEANUP_FAILED'
  for client in run.clients:
   try:await client.finish()
   except Exception:result['failure']=result['failure'] or 'PEER_CLEANUP_FAILED'
  for c in [*run.clients,*([actor] if actor else [])]:
   result['clients'].append({k:c.metrics.get(k) for k in ('errors','samples','lease_cleanup_confirmed')}|{'exit_code':c.proc.returncode if c.proc else None})
 if result['failure'] is None:
  try:
   readbacks=[]
   for i,account in enumerate(args.created_accounts):
    after,_=await lifecycle.gameplay.fixture(args,'inspect',account,label='npc-after-'+p.name);final=after['snapshot'];before=seeded[i]
    shots=result['observed']['shots'] if i==1 else 0
    if i==1 and not 1<=shots<=8:raise ValueError('INVALID_ACCEPTED_SHOTS')
    expected=json.loads(json.dumps(before['items']))
    rifle=next(x for x in expected if x['template']=='Rifle')
    mag=next(x for x in expected if x['template']=='Magazine' and x['parent_uid']==rifle['uid'])
    ammo=next(x for x in expected if x['template']=='Ammo' and x['parent_uid']==mag['uid'])
    rifle['h']-=.05*shots;mag['h']-=.02*shots;ammo['quantity']-=shots
    actual=json.loads(json.dumps(final['items']))
    for items in (expected,actual):
     for item in items:item.pop('slot',None)
    same=final['money']==500 and final['ammunition']==before['ammunition']-shots and final['loaded_ammo']==before['loaded_ammo']-shots
    same=same and len(actual)==len(expected)
    for e,v in zip(expected,actual):
     same=same and set(e)==set(v) and all(abs(e[k]-v[k])<.0001 if k in ('h','m') else e[k]==v[k] for k in e)
    if not same:raise ValueError('DURABLE_NO_PURCHASE_CONSERVATION')
    readbacks.append({'money':final['money'],'no_purchase_exact_items':True,'ammunition':final['ammunition'],'loaded_ammo':final['loaded_ammo']})
   result['durable_readback']=readbacks
  except Exception as e:result['failure']=str(e) if isinstance(e,ValueError) else type(e).__name__
 result['elapsed_seconds']=round(time.monotonic()-beginning,3)
 result['passed']=result['failure'] is None and len(result['clients'])==2 and all(c['exit_code']==0 and c['errors']==0 and c['lease_cleanup_confirmed'] for c in result['clients'])
 fault.write_private(p/'summary.json',result);print(json.dumps(result));return 0 if result['passed'] else 1
if __name__=='__main__':sys.exit(asyncio.run(main()))
