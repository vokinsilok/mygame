"""Адресная проверка actual production parser и двух immutable report paths; без SQL/сервисов."""
from pathlib import Path
import hashlib
import importlib.util
import json

R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
iso=load('carry_check_production_iso',R/'tools/s3/isolated-world.py')
adapter=load('carry_check_actual_adapter',D/'layout-carry-validator65.py')
protected=[adapter.ORIGINAL,adapter.PRIVATE/'load-sites.json',adapter.PRIVATE/'config.json',adapter.PRIVATE/'population.json',adapter.CARRY,adapter.DERIVED]
before={str(p):sha(p) for p in protected};cases=[]
try:iso.load_sites_report(adapter.ORIGINAL,adapter.ORIGINAL_SHA)
except RuntimeError as e:
    assert str(e)=='S3_QA_LOAD_SITES_EDITOR_SCENE_PROOF';cases.append('old_scene_identity_refusal_reproduced')
else:raise AssertionError('EXPECTED_ORIGINAL_REFUSAL')
direct,h=iso.load_sites_report(adapter.DERIVED,adapter.DERIVED_SHA)
assert h==adapter.DERIVED_SHA and len(direct['poses'])==50 and len(direct['passed_candidates'])==51 and len(direct['failed_candidates'])==4
cases.append('full_unmodified_production_validator_accepts_current_derived')
validate=adapter.make_validator(iso.load_sites_report)
for path in [adapter.ORIGINAL,adapter.PRIVATE/'load-sites.json']:
    report,h=validate(path,adapter.ORIGINAL_SHA)
    assert h==adapter.ORIGINAL_SHA and report==json.loads(adapter.ORIGINAL.read_text())
    assert report['author_sha_before'][adapter.SCENE]=='11e28c88999b6272eb2cac69f2163624e2137d1366798c3608acfe61bc9cd773'
    cases.append('immutable_identity_return_'+('private_r1' if path.parent==adapter.PRIVATE else 'source_r4'))
    try:validate(path,'0'*64)
    except ValueError as e:assert str(e)=='CARRY_ONLY_EXACT_ORIGINAL_R4'
    else:raise AssertionError('WRONG_PIN_ACCEPTED')
    cases.append('wrong_expected_sha_rejected_'+path.name)
assert {str(p):sha(p) for p in protected}==before
result={'status':'ACTUAL_PRODUCTION_PARSER_AND_STRICT_SOURCE_CARRY_CASES_PASS','cases':cases,'case_count':len(cases),'protected_files_before_after_exact':before,'adapter_sha256':sha(D/'layout-carry-validator65.py'),'check_sha256':sha(Path(__file__)),'no_SQL_services_native_builds_or_game_data_writes':True,'not_runtime_capacity_or_new_Editor_PASS':True}
with (D/'offline-cases65-r1.json').open('x') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'cases':len(cases),'result_sha256':sha(D/'offline-cases65-r1.json')}))
