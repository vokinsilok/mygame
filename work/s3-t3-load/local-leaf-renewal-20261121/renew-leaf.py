"""Обновляет только истёкший TEST ONLY leaf; CA/ключи/доверие клиента сохраняются."""
from pathlib import Path
import argparse,datetime as dt,hashlib,json,os,ssl,stat,subprocess,uuid

R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent
T=R.parent/'DevGame-local-s2/transport';PUBLIC=R/'apps/unity/DevGame/Assets/DevGame/S2/Resources/DevGameS2CA.txt'
NAME='devgame-world-s2.local';UTC=dt.timezone.utc
def call(*args,input=None):
 p=subprocess.run(['openssl',*args],input=input,capture_output=True,timeout=15)
 if p.returncode:raise RuntimeError('LOCAL_CERTIFICATE_COMMAND_FAILED')
 return p.stdout
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def info(p):
 value=ssl._ssl._test_decode_cert(str(p))
 return {'not_before_utc':dt.datetime.fromtimestamp(ssl.cert_time_to_seconds(value['notBefore']),UTC).isoformat(),
         'not_after_utc':dt.datetime.fromtimestamp(ssl.cert_time_to_seconds(value['notAfter']),UTC).isoformat(),
         'subject':value['subject'],'issuer':value['issuer'],'subject_alt_name':value.get('subjectAltName',()),
         'certificate_sha256':digest(p)}
def exclusive(p,data):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'wb') as f:f.write(data);f.flush();os.fsync(f.fileno())

p=argparse.ArgumentParser();p.add_argument('--execute-owned-expired-leaf-renewal',action='store_true',required=True);p.parse_args()
assert not any(x.is_symlink() for x in (T,*T.parents))
assert stat.S_IMODE(T.stat().st_mode)==0o700 and T.stat().st_uid==os.getuid()
files=[T/x for x in ('ca-key.pem','ca-cert.pem','server-key.pem','server-cert.pem')]
for f in files:
 s=f.lstat();assert stat.S_ISREG(s.st_mode) and stat.S_IMODE(s.st_mode)==0o600 and s.st_uid==os.getuid() and s.st_nlink==1
ca_key,ca,server_key,leaf=files
protected={f:f.read_bytes() for f in (ca_key,ca,server_key,PUBLIC)}
assert ca.read_bytes()==PUBLIC.read_bytes()
before=info(leaf);anchor=info(ca);now=dt.datetime.now(UTC)
assert now>=dt.datetime.fromisoformat(before['not_after_utc'])
assert before['subject_alt_name']==(('DNS',NAME),)
assert 'DevGame S2 TEST ONLY CA' in str(anchor['subject'])
anchor_expiry=dt.datetime.fromisoformat(anchor['not_after_utc'])
assert anchor_expiry>now+dt.timedelta(hours=48), 'CA_TOO_CLOSE_TO_EXPIRY'
lifetime_days=min(7, (anchor_expiry-now).days-1)
assert lifetime_days>=1
proof=D/'proof.json';assert not proof.exists()
token=uuid.uuid4().hex;csr=T/('leaf-renewal-'+token+'.csr');tmp=T/('leaf-renewal-'+token+'.pem');ext=D/'leaf-extensions.cnf'
exclusive(ext,b'basicConstraints=critical,CA:FALSE\nsubjectAltName=DNS:devgame-world-s2.local\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nauthorityKeyIdentifier=keyid,issuer\n')
exclusive(csr,call('req','-new','-key',str(server_key),'-subj','/CN='+NAME))
try:
 exclusive(tmp,call('x509','-req','-in',str(csr),'-CA',str(ca),'-CAkey',str(ca_key),'-set_serial','0x'+uuid.uuid4().hex,'-days',str(lifetime_days),'-sha256','-extfile',str(ext)))
 call('verify','-CAfile',str(ca),'-purpose','sslserver',str(tmp))
 new=info(tmp);assert new['subject']==before['subject'] and new['issuer']==before['issuer'] and new['subject_alt_name']==before['subject_alt_name']
 assert now<=dt.datetime.fromisoformat(new['not_after_utc'])<=anchor_expiry-dt.timedelta(hours=12)
 pub=call('x509','-in',str(tmp),'-pubkey','-noout')
 assert call('pkey','-pubin','-outform','DER',input=pub)==call('pkey','-in',str(server_key),'-pubout','-outform','DER')
 assert all(f.read_bytes()==data for f,data in protected.items())
 backup=T/('server-cert.expired-'+token+'.pem');exclusive(backup,leaf.read_bytes())
 os.replace(tmp,leaf)
 call('verify','-CAfile',str(ca),'-purpose','sslserver',str(leaf))
 assert all(f.read_bytes()==data for f,data in protected.items())
 result={'status':'EXPIRED_LOCAL_TEST_LEAF_RENEWED_SAME_CA_AND_KEYS','before':before,'after':info(leaf),'anchor':anchor,
         'old_public_certificate_backup':str(backup),'CA_keys_server_key_client_trust_byteexact':True,
         'only_server_certificate_replaced':True,'verification_not_disabled':True,'new_lifetime_days':lifetime_days,
         'code_builds_game_data_and_save_formats_unchanged':True,'native_retest_pending':True,
         'helper_sha256':digest(Path(__file__))}
 exclusive(proof,(json.dumps(result,ensure_ascii=False,indent=2)+'\n').encode())
 print(json.dumps({'status':result['status'],'proof_sha256':digest(proof),'new_expires_utc':result['after']['not_after_utc']}))
finally:
 for f in (csr,tmp):
  if f.exists():f.unlink()
