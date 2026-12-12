"""Baked C-хват: непрерывная деформация пальцев по анатомическим направляющим.
Оси существующей сетки не меняются: +Y ладонь, +Z пальцы, единицы метры.
"""
import math
CENTER=(-.025,.060,.090)
CYLINDER_RADIUS=.0325
# MCP/PIP/DIP/tip, оценены по геометрическим сечениям готовой Right руки.
FINGERS={
 'Index':[(-.074,-.007,.080),(-.084,.000,.125),(-.088,.017,.160),(-.086,.024,.184)],
 'Middle':[(-.039,-.026,.090),(-.042,-.020,.141),(-.036,.007,.184),(-.032,.025,.211)],
 'Ring':[(-.006,-.031,.082),(-.006,-.024,.136),(.000,.004,.178),(.009,.020,.201)],
 'Little':[(.024,-.024,.070),(.028,-.018,.111),(.035,.002,.147),(.036,.008,.169)],
}
def add(a,b):return tuple(x+y for x,y in zip(a,b))
def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def mul(a,s):return tuple(x*s for x in a)
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def length(a):return math.sqrt(dot(a,a))
def normalize(a):return mul(a,1/max(length(a),1e-12))
def smooth(a,b,v):t=max(0,min(1,(v-a)/(b-a)));return t*t*(3-2*t)
def closest(p,curve):
 best=None;start=0
 for a,b in zip(curve,curve[1:]):
  delta=sub(b,a);size=length(delta);t=max(0,min(1,dot(sub(p,a),delta)/(size*size)));q=add(a,mul(delta,t));res=sub(p,q);d=length(res)
  if best is None or d<best[0]:best=(d,start+t*size,q,normalize(delta),res)
  start+=size
 return best

def calibrate(points):
 values={name:[] for name in FINGERS}
 for p in points:
  if p[2]<.120 or p[1]>.065:continue
  entries=[(name,closest(p,c)) for name,c in FINGERS.items()];name,near=min(entries,key=lambda n:n[1][0]);d,s,q,t,res=near
  normal=normalize(cross(t,normalize(sub((1,0,0),mul(t,t[0])))))
  pad=dot(res,normal)
  if d<.025 and pad>0:values[name].append(pad)
 result={}
 for name,curve in FINGERS.items():
  samples=sorted(values[name]);pad=samples[min(len(samples)-1,int(len(samples)*.97))] if samples else .013
  pad=max(.010,min(.019,pad));R=CYLINDER_RADIUS+pad+.001
  B=curve[0];D=math.hypot(B[1]-CENTER[1],B[2]-CENTER[2]);phi=math.acos(R/D);theta0=math.atan2(B[2]-CENTER[2],B[1]-CENTER[1])-phi
  theta0%=2*math.pi
  T=(B[0],CENTER[1]+R*math.cos(theta0),CENTER[2]+R*math.sin(theta0));straight=length(sub(T,B));direction=normalize(sub(T,B));L=sum(length(sub(b,a)) for a,b in zip(curve,curve[1:]))
  result[name]={'radius':R,'sourcePad97':pad,'root':B,'tangentPoint':T,'straightLength':straight,'direction':direction,'theta0':theta0,'sourceLength':L,'arcAngleDegrees':math.degrees(max(0,L-straight)/R)}
 return result

def target(s,config):
 if s<=config['straightLength']:return add(config['root'],mul(config['direction'],s)),config['direction']
 theta=config['theta0']-(s-config['straightLength'])/config['radius'];R=config['radius']
 return (config['root'][0],CENTER[1]+R*math.cos(theta),CENTER[2]+R*math.sin(theta)),(0,math.sin(theta),-math.cos(theta))

def deform_point(p,config):
 thumb_w=smooth(.043,.078,p[1])*(1-smooth(.102,.125,p[2]))
 finger_delta=(0,0,0);entries=[]
 if p[2]>.053 and thumb_w<.999:
  for name,curve in FINGERS.items():
   d,s,q,t,res=closest(p,curve);entries.append((name,d,s,q,t,res))
  dmin=min(e[1] for e in entries);weights=[]
  for name,d,s,q,t,res in entries:
   w=math.exp(-((d-dmin)/.006)**2);region=smooth(FINGERS[name][0][2]-.014,FINGERS[name][0][2]+.019,p[2]);w*=region
   across=normalize(sub((1,0,0),mul(t,t[0])));normal=normalize(cross(t,across));target_q,target_t=target(s,config[name]);target_across=(1,0,0);target_n=normalize(cross(target_t,target_across))
   posed=add(target_q,add(mul(target_across,dot(res,across)),add(mul(target_n,dot(res,normal)),mul(target_t,dot(res,t)))))
   weights.append((w,sub(posed,p)))
  total=sum(w for w,_ in weights)
  if total>1e-8:
   # Region fade is retained so palm/wrist do not jump into a finger frame.
   strength=min(1,total)
   finger_delta=mul(tuple(sum(w*delta[k] for w,delta in weights)/total for k in range(3)),strength)
 thumb_delta=(0,0,0)
 if thumb_w>0:
  pivot=(-.030,.065,.035);q=sub(p,pivot);angle=math.radians(20);rot=(q[0],q[1]*math.cos(angle)-q[2]*math.sin(angle),q[1]*math.sin(angle)+q[2]*math.cos(angle));thumb_delta=sub(add(pivot,rot),p)
 return add(p,add(mul(finger_delta,1-thumb_w),mul(thumb_delta,thumb_w)))

def contact_surface(p,clearance=.0009):
 """Мягкое прижатие подушечек к цилиндру; запястье вне этой области не меняется."""
 if not CENTER[0]-.071<p[0]<CENTER[0]+.071:return p,0.0
 dy=p[1]-CENTER[1];dz=p[2]-CENTER[2];r=math.hypot(dy,dz);minimum=CYLINDER_RADIUS+clearance
 if r>minimum+.002:return p,0.0
 # Гладкий max без острого перехода в кольце контакта.
 target_r=(r+minimum+math.sqrt((r-minimum)**2+.0005**2))*.5
 if r<1e-8:return p,0.0
 posed=(p[0],CENTER[1]+dy*target_r/r,CENTER[2]+dz*target_r/r)
 return posed,target_r-r
