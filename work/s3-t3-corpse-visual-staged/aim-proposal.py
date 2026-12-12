"""Only a client-derived geometric aim proposal. No RPC/fire/operation/ACK or admission code."""
import math
import time


def need(ok,code):
    if not ok:raise ValueError(code)


def vector(value):
    need(type(value) is dict and all(type(value.get(k)) in (int,float) and math.isfinite(value[k]) for k in ('x','y','z')),'FRESH_FINITE_OWN_VECTOR')
    return [float(value[k]) for k in ('x','y','z')]


def propose(shooter,target,identity):
    need(identity['run_name']=='t3-visual-corpse-s3b-r1','ONLY_NEW_CORPSE_NAMESPACE')
    need(all(s.get('run_id')==identity['run_id'] and s.get('server_id')==identity['server_id'] and s.get('protocol')==204
             and s.get('ready') is True and s.get('complete') is True for s in (shooter,target)),'EXACT_FRESH_OWNED_PAIR_HEADERS')
    now=time.time();need(all(type(s.get('unix_seconds')) in (int,float) and math.isfinite(s['unix_seconds']) and -.5<=now-s['unix_seconds']<=3 for s in (shooter,target))
                         and abs(shooter['unix_seconds']-target['unix_seconds'])<=1,'FRESH_PAIRED_OWN_SNAPSHOTS_NOT_OLD_FRAMES')
    need(shooter['owner_public_id']==identity['public_ids']['2'] and target['owner_public_id']==identity['public_ids']['3']
         and shooter['owner_client_id']!=target['owner_client_id'],'DISTINCT_ACTUAL_ORDINARY_OWNER_PAIR')
    for s in (shooter,target):
        m=s['medical'];p=s['owner_aim_projection']
        need(s['life']==0 and s['sleeping'] is False and s['blood']==5000 and m['shock']==m['pain']==0
             and m['body_health']==[40,100,80,60,60,80,80] and m['body_bleeding']==[0]*7,'HEALTHY_UNINJURED_BEFORE_SINGLE_SHOT')
        need(p['stance']==0 and p['lean']==0 and vector(p['player_local_scale'])==[1,1,1],'REAL_UPRIGHT_UNSCALED_CAPSULE_ONLY')
        need(s['clothing_projection']['owner_equipment_flags']==28,'ORDINARY_NO_ARMOR_HELMET_WITH_EXISTING_CLOTHES')
    a=shooter['owner_aim_projection'];b=target['owner_aim_projection'];eye=vector(a['server_eye_position']);victim=vector(b['player_position'])
    attacker=vector(a['player_position']);distance=math.dist(attacker,victim)
    need(2<=distance<=5 and all(p[0]**2+(p[2]-6)**2>12**2 for p in (attacker,victim)),'PAIR_CLOSE_BOTH_OUTSIDE_TRADER_PROTECTION')
    height=b['capsule_height'];yaw=a['yaw_degrees']
    need(type(height) in (int,float) and math.isfinite(height) and 1.5<=height<=2.2 and type(yaw) in (int,float) and math.isfinite(yaw),'ACTUAL_CAPSULE_HEIGHT_AND_YAW')
    right=[math.cos(math.radians(yaw)),0,-math.sin(math.radians(yaw))]
    base=[eye[i]-.205*(i==1)+.22*right[i] for i in range(3)]
    head=[victim[i]+.92*height*(i==1) for i in range(3)]
    delta=[head[i]-base[i] for i in range(3)];length=math.sqrt(sum(x*x for x in delta));need(length>1.37,'TARGET_NOT_INSIDE_MUZZLE_OFFSET')
    aim=[x/length for x in delta];origin=[base[i]+1.37*aim[i] for i in range(3)]
    return {'kind':'PROPOSED_CLIENT_GEOMETRY_ONLY_NOT_FIRED','base_muzzle':dict(zip(('x','y','z'),base)),
            'head_target':dict(zip(('x','y','z'),head)),'normalized_aim':dict(zip(('x','y','z'),aim)),
            'nominal_origin':dict(zip(('x','y','z'),origin)),'head_fraction':.92,'source_head_threshold':.84,
            'server_authoritative_pose':False,'target_ray_clear_observed':False,'ballistic_hit_proof':False,'fire_or_ACK_generated':False}
