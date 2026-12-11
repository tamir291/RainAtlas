"""Cache numeric room bounds and spawn metadata from Rain World Map."""
import json, concurrent.futures, subprocess, pathlib
def get(url):
    return json.loads(subprocess.check_output(['curl','-fsSL','--retry','3','--max-time','40',url]))
cats=get('https://rain-world-map.github.io/slugcats.json')
out=pathlib.Path('AtlasData')
out.mkdir(exist_ok=True)
def load(pair):
    c,r=pair
    file=out/(c+'-'+r+'.txt')
    if file.exists():return
    repo='vanilla' if c in ('white','yellow','red') else 'msc'
    d=get(f'https://raw.githubusercontent.com/rain-world-map/{repo}/main/{c}/{r.lower()}/region.json')
    lines=[]
    if 'copyingrooms' in d:lines.append('copy '+d['copyingrooms'])
    for f in d.get('room_features',[]):
        x,y=zip(*f['geometry']['coordinates'][0])
        lines.append('%s %.2f %.2f'%(f['properties']['name'],min(x)/20,max(y)/20))
    for f in d.get('spawn_features',[]):
        p=f['properties']
        if p['room']=='OFFSCREEN':continue
        lines.append('den '+p['room']+' '+', '.join(str(s.get('amount',1))+'x '+str(s.get('creature','?')) for s in p['spawns']))
    file.write_text('\n'.join(lines))
with concurrent.futures.ThreadPoolExecutor(5) as pool:
    list(pool.map(load,[(c,r) for c in cats for r in cats[c]['regions']]))
