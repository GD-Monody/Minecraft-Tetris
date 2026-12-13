"""Render the Substrata score. Python 3.10+, numpy, soundfile >= 0.13."""
from pathlib import Path
from functools import lru_cache
import numpy as np
import soundfile as sf

RATE = 44100
OUT = Path(__file__).resolve().parents[1] / 'Assets/Resources/Music'
# BPM, tonic, bass degrees, two four-bar phrases (0 = breath), ensemble
SCORE = [
    (76, 62,'14362551','3508653202350201','6089756405365210',0), # Skylight
    (94, 58,'64153645','3067532050321203','5809563070563502',1), # Tumbled Glass
    (84, 60,'42615324','8053560302532100','4560835009653002',2), # Driftwood
    (108,65,'16254325','5320356080565320','3021465078565020',3), # Switchback
    (80, 63,'36414251','7503560350203501','9650864056453210',0), # Blue Hour
    (98, 61,'41562451','6085385020353210','4506053090865300',2), # Terraces
    (88, 57,'62514365','3205306087653200','0865375023465030',1), # Rainwell
    (104,62,'14563245','1058302360532050','8036054290875600',3), # Conveyor
    (72, 59,'43612561','5080935060530201','3025056090856300',0), # Night Snow
    (92, 64,'25164325','2560353085302035','6504890560321000',2), # Ripple
    (112,60,'65414625','8650356830250350','4650865097563020',3), # Hot Springs
    (82, 65,'14632541','3052805360532001','0890653045603200',1), # Porcelain
    (96, 59,'41362515','6530865305203500','2465603290853205',2), # Foundry
    (78, 61,'64354121','6089056503205300','3508623098560302',0), # Quiet Fault
    (102,63,'16452345','3502605358321050','5064895060353200',3), # Lift
    (86, 58,'24153641','2060583056503210','9308565046503002',1), # Mosslight
]

@lru_cache(256)
def voice(kind, pitch, length):
    t = np.arange(int(RATE*(length+.8)), dtype='f')/RATE
    phase = 2*np.pi*440*2**((pitch-69)/12)*t
    s = np.sin
    if kind == 'felt':
        wave = (s(phase)+.38*s(phase*2.002)*np.exp(-3*t)+.16*s(phase*3.01)*np.exp(-6*t))
        wave = (wave+.32*s(phase*.998))*np.exp(-1.65*t)
    elif kind == 'chime':
        wave = s(phase+.91*np.exp(-6*t)*s(phase*2.01))*np.exp(-2.2*t)
    elif kind == 'reed':
        wave = (s(phase+.14*s(31*t))+.12*s(3*phase))*np.exp(-1.1*t)*(1-np.exp(-28*t))
    elif kind == 'pad':
        wave = (s(phase*.997)+s(phase*1.003)+.25*s(2*phase))*.5*(1-np.exp(-4*t))
    elif kind == 'bass':
        wave = (s(phase)+.32*s(2*phase)+.09*s(3*phase))*np.exp(-.84*t)
    elif kind == 'kick':
        wave = s(340*t+9*(1-np.exp(-40*t)))*np.exp(-12*t)
    else:
        noise = np.random.default_rng(71).standard_normal(len(t),dtype='f')
        wave = (noise-.85*np.roll(noise,1))*np.exp(-38*t)
    return wave*(1-np.exp(-330*t))*np.exp(-8*np.maximum(0,t-length))

def render(i):
    bpm,key,roots,a,b,style = SCORE[i]
    beat = 60/bpm
    rng = np.random.default_rng(i+53)
    mix = np.zeros((int((160*beat+4)*RATE),2),'f')
    def degree(d):
        return key+12*((d-1)//7)+[0,2,4,5,7,9,11][(d-1)%7]
    def play(pos,kind,n,dur,level,pan=0):
        start = int(RATE*(.08+(4*bar+pos)*beat+rng.uniform(-.009,.009)))
        x = voice(kind,n,round(dur*beat,3))
        gain = level*rng.uniform(.88,1.06)
        for c,scale in enumerate((1-pan,1+pan)):
            mix[start:start+len(x),c] += x*(gain*scale**.5)

    for bar in range(40):
        section,j = divmod(bar,8)
        root = int(roots[(j+ (4 if section==2 else 0))%8])
        if bar>=38:
            root = int(roots[0]) if bar==39 else 5
        bass = degree(root)-24
        if bass<35:
            bass += 12
        chord = [degree(root+x)-12 for x in [0,2,4,8]]
        for k,n in enumerate(chord):
            play(.045*k,'pad',n if n<69 else n-12,3.48,.092,(k-1.5)*.34)
        play(0,'bass',bass,2.85,.39)
        if section in (1,3) and style:
            play(2.5,'bass',bass+7,.68,.22)
        if bar==39:
            play(.15,'felt',degree(root),3,.4)
            break
        pattern = ('0246','036','0257','01356')[style]
        if section!=4 or j<4:
            for k,p in enumerate(pattern):
                n = chord[[1,2,3,2,0][k]]
                play(int(p)*.5,'felt',n,.68,.138,(-1)**k*.46)
        if section in (1,2,3) and style:
            for p in ([0,2],[0,2.5],[0,3],[0,1.5,2.75])[style]:
                play(p,'kick',0,.4,.26)
            for p in range(4):
                play(p+.52,'air',0,.18,.038 if p%2 else .022,.28)
        motif = (a,a,b,b,a)[section] if j<4 else (b,b,a,a,b)[section]
        rhythm = ((0,1.5,2,3),(0,.75,2,2.5),(0,1,1.5,3),(0,.5,1.5,2.75))[style]
        for k,pos in enumerate(rhythm):
            d = int(motif[j%4*4+k])
            if not d or (section==0 and j<4 and k==1) or (section==4 and k%2):
                continue
            if section==2 and j<4:
                d -= 2
            lead = ('felt','chime','reed','chime')[style]
            play(pos,lead,degree(d),(.95,.65,.85,.62)[k],.33,-.09)
            if section==3 and k==0:
                play(pos+.03,'chime',degree(d)+12,1,.077,.4)
    # Diffuse stereo reflections and a quiet dotted-eighth echo.
    dry = mix.copy()
    for delay,g in [(.053,.12),(.087,.094),(.139,.07),(.75*beat,.12),(1.5*beat,.06)]:
        offset = int(delay*RATE)
        mix[offset:] += dry[:-offset,::-1]*g
    for delay in (.31,.53,.82,1.17,1.63):
        offset = int(delay*RATE)
        mix[offset:] += dry[:-offset]*.052
    mix *= .089/np.sqrt(np.mean(mix**2))
    mix = .94*np.tanh(mix/.94)
    mix[-RATE*3:] *= np.linspace(1,0,RATE*3)[:,None]
    path = OUT / ('substrata_%02d.ogg'%i if i else 'menu_01.ogg')
    with sf.SoundFile(path,"w",RATE,2,compression_level=.47) as file:
        for start in range(0,len(mix),8192):
            file.write(mix[start:start+8192])
    print(path.name, len(mix)//RATE, flush=True)

if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(3) as pool:
        list(pool.map(render,range(len(SCORE))))

