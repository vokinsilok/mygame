"""Source-only adapter for one fixed actor5/operation trace in the existing owned load world."""
from pathlib import Path
import ast,hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;old=R/'work/s3-t3-load/worker-bounded-v9-staged/run-isolated-workers2.py';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();assert sha(old)=='515511f88042dc32f18a5e96f870254907a96455b9908d4e2f9b12c8fb5a55fb';s=old.read_text()
helper='''def survival_trace_plan(values, source):
    if source is None:
        return None
    path = Path(os.path.abspath(source))
    private = isolated.run_path(values['run']) / 'private'
    if (values.get('run') != 't3-load-meshy-r1' or values.get('root') != str(ROOT)
            or values.get('run_id') != 'bc9ee4be9d0d45328050e01786dadb67'
            or values.get('server') != '8c602664-a183-4e3e-8b49-37dc65132e67'
            or values.get('ready') is not True or values.get('sustain_supplies') is not True
            or values.get('initial_profile','baseline') != 'baseline' or path.parent != private
            or not re.fullmatch(r'survival-trace-plan-[0-9a-f]{32}[.]json',path.name)
            or any(p.is_symlink() for p in (path,*path.parents))):
        raise RuntimeError('SURVIVAL_TRACE_EXISTING_OWNED_LOAD_ONLY')
    plan = isolated.read_json(path,private=True)
    if (set(plan) != {'purpose','run_id','server_id','actor_ordinal','actor_id','operation','case_id'}
            or plan['purpose'] != isolated.PURPOSE or plan['run_id'] != values['run_id']
            or plan['server_id'] != values['server'] or plan['actor_ordinal'] != 5
            or not re.fullmatch(r'[a-zA-Z0-9_-]{1,48}',plan['case_id'])):
        raise RuntimeError('SURVIVAL_TRACE_FIXED_PLAN')
    for key in ('actor_id','operation'):
        parsed=uuid.UUID(plan[key])
        if parsed.int==0 or str(parsed)!=plan[key]:raise RuntimeError('SURVIVAL_TRACE_CANONICAL_GUID')
    population=isolated.read_json(private/'population.json',private=True)
    if (population.get('run_id')!=values['run_id'] or population.get('server_id')!=values['server']
            or population.get('seeded') is not True or len(population.get('accounts',[]))!=50
            or len([row for row in population['accounts'] if row.get('ordinal')==5 and row.get('account_id')==plan['actor_id']])!=1):
        raise RuntimeError('SURVIVAL_TRACE_EXISTING_ACTOR5')
    raw=path.read_bytes();return dict(plan,source=str(path),sha256=hashlib.sha256(raw).hexdigest())


'''
repl=[('class Route:\n',helper+'class Route:\n'),
 ('def __init__(self, name, phases=None, qa_weapon_fault_plan=None, qa_wrong_world_trace=False, qa_auction_race_plan=None):','def __init__(self, name, phases=None, qa_weapon_fault_plan=None, qa_wrong_world_trace=False, qa_auction_race_plan=None, qa_survival_trace_plan=None):'),
 ("        self.auction_race = auction_race_plan(self.values, qa_auction_race_plan)","        self.auction_race = auction_race_plan(self.values, qa_auction_race_plan)\n        self.survival_trace = survival_trace_plan(self.values, qa_survival_trace_plan)\n        if self.survival_trace and (self.auction_race or self.weapon_fault or self.wrong_world_trace):raise RuntimeError('SURVIVAL_TRACE_FORBIDS_OTHER_TRACE_FAULT')"),
 ("        self.values = isolated.load(self.run)\n        if self.auction_race", "        self.values = isolated.load(self.run)\n        if self.survival_trace and survival_trace_plan(self.values,self.survival_trace['source']) != self.survival_trace:raise RuntimeError('SURVIVAL_TRACE_PLAN_CHANGED')\n        if self.auction_race"),
 ("        env = isolated.environment(self.values, container=True)\n", "        env = isolated.environment(self.values, container=True)\n        if self.survival_trace:\n            env.update(DEVGAME_SYNTHETIC_TEST='1',DEVGAME_S3_QA_SURVIVAL_TRACE_OPERATION=self.survival_trace['operation'],DEVGAME_S3_QA_SURVIVAL_TRACE_ACTOR=self.survival_trace['actor_id'])\n"),
 ("                    if self.wrong_world_trace:\n                        state['qa_wrong_world_trace']", "                    if self.survival_trace:\n                        state['qa_survival_trace'] = {key:self.survival_trace[key] for key in ('purpose','sha256','operation','actor_ordinal','case_id')}\n                    if self.wrong_world_trace:\n                        state['qa_wrong_world_trace']"),
 ("    args = parser.parse_args()\n", "    parser.add_argument('--qa-survival-trace-plan',type=Path,required=True,help='Existing owned load actor5 one-operation observation only')\n    args = parser.parse_args()\n    if (args.run!='t3-load-meshy-r1' or args.prepare_population or args.sustain_supplies or args.load_sites is not None or args.initial_profile!='baseline' or args.common_only or args.qa_weapon_fault_plan or args.qa_wrong_world_trace or args.qa_auction_race_plan):parser.error('survival trace: existing load actor5 only, no seed or other trace/fault')\n"),
 ("route = Route(args.run, args.phases, args.qa_weapon_fault_plan, args.qa_wrong_world_trace, args.qa_auction_race_plan)","route = Route(args.run, args.phases, args.qa_weapon_fault_plan, args.qa_wrong_world_trace, args.qa_auction_race_plan, args.qa_survival_trace_plan)")]
for a,b in repl:assert s.count(a)==1,(a[:80],s.count(a));s=s.replace(a,b)
new=D/'run-isolated-survival-trace.py';assert not new.exists();new.write_text(s);ast.parse(s);back=s
for a,b in reversed(repl):assert back.count(b)==1;back=back.replace(b,a)
assert back==old.read_text();p=D/'trace-route-source-inverse.json';p.write_text(json.dumps({'status':'SOURCE_ONLY_TRACE_ROUTE_NOT_EXECUTED','old':{'path':str(old),'sha256':sha(old)},'new':{'path':str(new),'sha256':sha(new)},'ordered_replacements':repl,'full_inverse_exact':True,'only_existing_owned_load_actor5_one_operation_no_prepare_seed_or_other_trace':True,'same_common_world_lifecycle_workers2_args_readonly_mount':True,'explicit_runtime_qa_survival_trace_metadata':True},ensure_ascii=False,indent=2)+'\n');print(json.dumps({'route_sha256':sha(new),'inverse_sha256':sha(p)}))
