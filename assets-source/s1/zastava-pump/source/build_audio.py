"""Оригинальные синтезированные петли и короткие сигналы S1; без записей/внешних сэмплов."""
from pathlib import Path
import math, random, struct, wave
root=Path(__file__).resolve().parents[4]
out=root/'apps/unity/DevGame/Assets/DevGame/S1/Content/Audio'
rate=22050; seconds=12; count=rate*seconds
random.seed(281026)
for name in ['Wind','Pump']:
 samples=[]; low=0
 for i in range(count):
  t=i/rate; low=.96*low+.04*random.uniform(-1,1)
  if name=='Wind': value=low*(.30+.12*math.sin(math.tau*t/12))
  else: value=.11*math.sin(math.tau*50*t)+.035*math.sin(math.tau*100*t)+low*.08
  samples.append(value)
 # Crossfade one second; each file loops without a sample discontinuity.
 blend=rate
 for i in range(blend):
  a=i/blend
  samples[count-blend+i]=samples[count-blend+i]*(1-a)+samples[i]*a
 samples=samples[blend:]
 with wave.open(str(out/(name+'.wav')),'wb') as f:
  f.setnchannels(1); f.setsampwidth(2); f.setframerate(rate)
  f.writeframes(b''.join(struct.pack('<h',int(max(-1,min(1,x))*32767)) for x in samples))

# Собственный вымышленный выстрел: импульс давления, фильтрованный треск,
# затухающий корпусный резонанс и короткий хвост; не запись реального оружия.
for name, duration in [('CarbineShot',.62), ('DetectorPing',.23)]:
 samples=[]; low=0; random.seed(281027)
 for i in range(int(duration*rate)):
  t=i/rate; noise=random.uniform(-1,1); low=.8*low+.2*noise
  if name=='CarbineShot':
   pressure=.42*math.sin(math.tau*(115*t+95*t*t))*math.exp(-t*32)
   crack=noise*.6*math.exp(-t*110)
   body=low*.6*math.exp(-t*10)
   value=(pressure+crack+body)*min(1,t/.0005)
  else:
   envelope=math.sin(math.pi*min(t/.23,1))**2*math.exp(-t*9)
   value=(math.sin(math.tau*1760*t)+.20*math.sin(math.tau*3520*t))*.5*envelope
  # End all one-shots exactly at zero to avoid a playback click.
  value*=min(1,(duration-t)/.015)
  samples.append(value)
 with wave.open(str(out/(name+'.wav')),'wb') as f:
  f.setnchannels(1); f.setsampwidth(2); f.setframerate(rate)
  f.writeframes(b''.join(struct.pack('<h',int(max(-1,min(1,x))*32767)) for x in samples))
