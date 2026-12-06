const $ = id => document.getElementById(id);
const canvas = $('map'), ctx = canvas.getContext('2d');
const backdrop = document.createElement('canvas'), base = backdrop.getContext('2d');
const cache = new Map();
const formatter = new Intl.DateTimeFormat('en-CA',{timeZone:'Europe/Zurich',year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'});
let network, editions, sessions=[], vehicles=[], selectedId=null, following=false, zoom=1, x=0, y=0, width=1, height=1, ratio=1;
let listSignature='', dirty=true, drag, loadingKey='', requestedKey='', loaded=false;
let stations=[], border=new Map(), stationContext='';
const media=matchMedia('(max-width:720px)');
function showList(on){$('sidebar').hidden=!on;document.querySelector('.app').classList.toggle('list-hidden',!on);$('show-list').setAttribute('aria-expanded',on);}
showList(!media.matches);
function fetchData(name){
  if(!cache.has(name)){
    const promise=fetch('data/'+name+(name==='editions'?'.json':'.gz')).then(async response=>{
      if(!response.ok) throw Error('Data request failed');
      if(name==='editions') return response.json();
      const stream=response.body.pipeThrough(new DecompressionStream('gzip'));
      return new Response(stream).json();
    }).catch(error=>{cache.delete(name);throw error;});
    cache.set(name,promise);
  }
  return cache.get(name);
}
function timeNow(){
  const t=Object.fromEntries(formatter.formatToParts(new Date()).map(v=>[v.type,v.value]));
  const day=[t.year,t.month,t.day].join('-');
  const yesterday=new Date(Date.parse(day+'T00:00:00Z')-86400000).toISOString().slice(0,10);
  return {day,yesterday,seconds:+t.hour*3600 + +t.minute*60 + +t.second};
}
function clock(value){
  const minutes=Math.floor(value/60)%1440;
  return String(Math.floor(minutes/60)).padStart(2,'0')+':'+String(minutes%60).padStart(2,'0');
}
function runs(services,id,day){
  const [first,last,mask,exceptions]=services[id];
  const override=exceptions[day.replaceAll('-','')];
  if(override!==undefined)return override===1;
  const weekday=(new Date(day+'T00:00:00Z').getUTCDay()+6)%7;
  return day>=first&&day<=last&&Boolean(mask&(1<<weekday));
}
function createBorder(){
  for(const ring of network.b)for(let i=0;i<ring.length;i+=2){
    const j=(i+2)%ring.length;
    const a=ring[i],b=ring[i+1],c=ring[j],d=ring[j+1];
    if(b===d)continue;
    for(let k=Math.floor(Math.min(b,d)/5000);k<=Math.floor(Math.max(b,d)/5000);k++){
      if(!border.has(k))border.set(k,[]);
      border.get(k).push([a,b,c,d]);
    }
  }
}
function inSwitzerland(lon,lat){
  let inside=false;
  for(const [a,b,c,d] of border.get(Math.floor(lat/5000))??[]){
    if((b>lat)!==(d>lat)&&lon<a+(c-a)*(lat-b)/(d-b))inside=!inside;
  }
  return inside;
}
const scale=()=>Math.min(width/4.9,height/3.3)*zoom/1e6;
function project(lon,lat){const s=scale();return [width/2+x+(lon-8225000)*s,height/2+y-(lat-46815000)*s*1.46];}
function reset(){following=false;zoom=1;x=y=0;dirty=true;render();}
function changeZoom(f,cx=width/2,cy=height/2){
  const previous=zoom;
  zoom=Math.max(.75,Math.min(150,zoom*f));
  x=cx-width/2+(width/2+x-cx)*zoom/previous;
  y=cy-height/2+(height/2+y-cy)*zoom/previous;
  dirty=true;render();
}
function centre(train){
  const p=project(train.lon,train.lat);
  x+=width/2-p[0];y+=height*.45-p[1];dirty=true;
}
function routeContext(train){
  return train ? train.key : '';
}
function drawBase(train){
  base.setTransform(ratio,0,0,ratio,0,0);
  base.fillStyle='#152632';base.fillRect(0,0,width,height);
  base.beginPath();
  for(const ring of network.b){
    for(let i=0;i<ring.length;i+=2){const p=project(ring[i],ring[i+1]);i?base.lineTo(...p):base.moveTo(...p);}
    base.closePath();
  }
  base.fillStyle='#223a40';base.fill('evenodd');base.strokeStyle='#54736e';base.lineWidth=1;base.stroke();
  base.beginPath();
  for(const rail of network.r){
    for(let i=0;i<rail.length;i+=2){const p=project(rail[i],rail[i+1]);i?base.lineTo(...p):base.moveTo(...p);}
  }
  base.strokeStyle=zoom>3?'#81a9a6':'#648789';base.lineWidth=zoom>3?1.55:1;base.stroke();
  const source=train ? train.stops.filter((_,i)=>i%3===0).map(id=>train.index.stations[id]) : stations;
  const occupied=[], names=new Set();
  const cellSize=train?25:zoom<2?53:zoom<5?29:12;
  const cells=new Set();
  base.font=(train?'600 ':'')+'13px system-ui';
  for(const [name,lon,lat] of source){
    if(!inSwitzerland(lon,lat))continue;
    const [px,py]=project(lon,lat);
    if(px<8||py<8||px>width-8||py>height-45)continue;
    const cell=Math.floor(px/cellSize)+':'+Math.floor(py/cellSize);
    if(cells.has(cell)&&!train)continue;
    cells.add(cell);
    base.beginPath();base.arc(px,py,train?3.4:2.2,0,Math.PI*2);
    base.fillStyle=train?'#88ebd5':'#d1e1e7';base.fill();
    const w=base.measureText(name).width;
    if(names.has(name)||px+w+12>width)continue;
    if(occupied.some(r=>px+7<r[2]&&px+w+12>r[0]&&py-7<r[3]&&py+9>r[1]))continue;
    occupied.push([px+7,py-7,px+w+12,py+9]);names.add(name);
    base.lineWidth=4;base.lineJoin='round';base.strokeStyle='#182b34';base.strokeText(name,px+8,py+4);
    base.fillStyle=train?'#dcfff5':'#e2eff0';base.fillText(name,px+8,py+4);
  }
  dirty=false;
}
function render(){
  if(!network)return;
  const train=vehicles.find(t=>t.key===selectedId);
  const context=routeContext(train);
  if(stationContext!==context){stationContext=context;dirty=true;}
  if(dirty)drawBase(train);
  ctx.setTransform(ratio,0,0,ratio,0,0);
  ctx.drawImage(backdrop,0,0,width,height);
  const visible=matches();
  for(const item of visible){
    if(item===train)continue;
    drawTrain(item,false);
  }
  if(train)drawTrain(train,true);
  updateDetail(train);
}
function drawTrain(train,active){
  const [px,py]=project(train.lon,train.lat);
  if(px<0||py<0||px>width||py>height)return;
  ctx.save();ctx.translate(px,py);
  if(active){ctx.beginPath();ctx.arc(0,0,15,0,Math.PI*2);ctx.fillStyle='#75e3cf54';ctx.fill();}
  ctx.rotate(train.angle);ctx.beginPath();ctx.moveTo(active?10:6,0);ctx.lineTo(-5,-4);ctx.lineTo(-3,0);ctx.lineTo(-5,4);ctx.closePath();ctx.fillStyle=active?'#a5ffe9':'#75e3cf';ctx.fill();ctx.restore();
}
function calculateVehicles(now){
  const result=[];
  for(const session of sessions){
    const seconds=now.seconds+(session.day===now.day?0:86400);
    for(const [id,line,number,service,calls] of session.trips){
      if(seconds<calls[1]||seconds>=calls.at(-1))continue;
      let pos=0;
      while(pos+3<calls.length&&calls[pos+2]<=seconds)pos+=3;
      const prev=Math.max(0,pos-3),a=session.index.stations[calls[prev]],b=session.index.stations[calls[pos]];
      const fraction=pos===0||seconds>=calls[pos+1]?1:Math.max(0,Math.min(1,(seconds-calls[prev+2])/Math.max(1,calls[pos+1]-calls[prev+2])));
      const lon=a[1]+(b[1]-a[1])*fraction,lat=a[2]+(b[2]-a[2])*fraction;
      if(!inSwitzerland(lon,lat))continue;
      const ahead=session.index.stations[calls[Math.min(calls.length-3,pos+3)]];
      const from=fraction===1?b:a,to=fraction===1?ahead:b;
      const destination=session.index.stations[calls.at(-3)][0];
      result.push({key:session.day+':'+id,line:line||String(number||'Train'),destination,lon,lat,angle:Math.atan2(-(to[2]-from[2])*1.46,to[1]-from[1]),
        next:b[0],atPlatform:seconds>=calls[pos+1],stops:calls,pos,index:session.index,number});
    }
  }
  return result.sort((a,b)=>a.line.localeCompare(b.line,'fr',{numeric:true})||a.destination.localeCompare(b.destination,'fr'));
}
async function tick(){
  const now=timeNow();
  const targets=[{day:now.day,bucket:Math.floor(now.seconds/21600)}];
  if(now.seconds<86400)targets.push({day:now.yesterday,bucket:Math.floor((now.seconds+86400)/21600)});
  const key=targets.map(t=>t.day+':'+t.bucket).join('/');
  if(key!==loadingKey&&key!==requestedKey){
    requestedKey=key;
    try{
      const ready=await Promise.all(targets.map(async target=>{
        const edition=editions.find(e=>target.day>=e.first&&target.day<=e.last&&e.buckets[target.bucket]);
        if(!edition)return null;
        const [index,trips]=await Promise.all([fetchData('index-'+edition.year),fetchData('trips-'+edition.year+'-'+target.bucket)]);
        return {day:target.day,index,trips:trips.filter(row=>runs(index.services,row[3],target.day))};
      }));
      if(requestedKey!==key)return;
      sessions=ready.filter(Boolean);loaded=true;loadingKey=key;
      const placeIndex=ready[0]?.index??ready[1]?.index;
      const unique=new Map();
      for(const stop of placeIndex?.stations??[])if(!unique.has(stop[0])&&inSwitzerland(stop[1],stop[2]))unique.set(stop[0],stop);
      stations=[...unique.values()];dirty=true;
    } catch(error){
      if(requestedKey===key){$('source').textContent='Chargement des horaires indisponible';$('empty').textContent='Impossible de charger les horaires. Réessaie dans quelques secondes.';}
    } finally {if(requestedKey===key)requestedKey='';}
  }
  if(loadingKey!==key)return;
  const current=timeNow();
  vehicles=calculateVehicles(current);
  const train=vehicles.find(t=>t.key===selectedId);
  if(!train){selectedId=null;following=false;}
  if(train&&following)centre(train);
  const hasHours=editions.some(e=>current.day>=e.first&&current.day<=e.last);
  $('source').textContent=hasHours?'Positions estimées d’après les horaires':'Aucun horaire pour cette date';
  updateList();render();
}
function matches(){
  const query=$('search').value.trim().toLocaleLowerCase('fr');
  if(!query)return vehicles;
  return vehicles.filter(train=>[train.line,String(train.number),train.destination,...train.stops.filter((_,i)=>i%3===0).map(id=>train.index.stations[id][0])].some(label=>label.toLocaleLowerCase('fr').includes(query)));
}
function select(id){
  selectedId=id;following=false;dirty=true;
  if(media.matches)showList(false);
  updateList();render();
}
function updateList(){
  const list=$('list'), items=matches();
  $('count').textContent=loaded?String(items.length):'';
  $('empty').hidden=items.length>0;
  if(loaded)$('empty').textContent=$('search').value?'Aucun train ne correspond.':'Aucun train à afficher à cette heure.';
  const signature=items.map(t=>t.key+':'+t.next).join('|')+'/'+selectedId;
  if(signature===listSignature)return;
  listSignature=signature;
  const focused=document.activeElement?.dataset?.key;
  const fragment=document.createDocumentFragment();
  for(const train of items){
    const item=document.createElement('li'), button=document.createElement('button'), line=document.createElement('span'),
      block=document.createElement('span'), destination=document.createElement('strong'), next=document.createElement('small');
    button.dataset.key=train.key;button.setAttribute('aria-current',train.key===selectedId?'true':'false');
    line.className='line';line.textContent=train.line;block.className='row-text';destination.textContent=train.destination;
    next.textContent=(train.atPlatform?'À quai · ':'Prochain arrêt · ')+train.next;
    block.append(destination,next);button.append(line,block);item.append(button);fragment.append(item);
  }
  list.replaceChildren(fragment);
  if(focused)[...list.querySelectorAll('button')].find(b=>b.dataset.key===focused)?.focus({preventScroll:true});
}
function updateDetail(train){
  $('detail').hidden=!train;if(!train)return;
  $('detail-line').textContent=train.line;$('destination').textContent=train.destination;
  $('next-stop').textContent=train.next;$('next-time').textContent=clock(train.stops[train.pos+1]);
  $('follow').textContent=following?'Arrêter le suivi':'Suivre le train';
  $('follow').setAttribute('aria-pressed',String(following));
  const next=[];
  for(let i=train.pos+3;i<Math.min(train.stops.length,train.pos+12);i+=3){
    const li=document.createElement('li'), name=document.createElement('span'), time=document.createElement('time');
    name.textContent=train.index.stations[train.stops[i]][0];time.textContent=clock(train.stops[i+1]);li.append(name,time);next.push(li);
  }
  $('stops').replaceChildren(...next);
}
$('list').addEventListener('click',event=>{const button=event.target.closest('button');if(button)select(button.dataset.key);});
$('search').addEventListener('input',()=>{updateList();render();});
$('show-list').addEventListener('click',()=>{showList($('sidebar').hidden);if(!$('sidebar').hidden)$('search').focus();});
$('close-detail').addEventListener('click',()=>{selectedId=null;following=false;updateList();render();});
$('follow').addEventListener('click',()=>{const train=vehicles.find(t=>t.key===selectedId);if(!train)return;following=!following;if(following){zoom=Math.max(zoom,16);centre(train);}render();});
$('zoom-in').addEventListener('click',()=>changeZoom(1.35));$('zoom-out').addEventListener('click',()=>changeZoom(1/1.35));$('reset').addEventListener('click',reset);
canvas.addEventListener('wheel',e=>{e.preventDefault();changeZoom(e.deltaY<0?1.21:1/1.21,e.offsetX,e.offsetY);},{passive:false});
canvas.addEventListener('pointerdown',e=>{if(e.button!==0)return;canvas.setPointerCapture(e.pointerId);drag={x:e.clientX,y:e.clientY,travel:0};});
canvas.addEventListener('pointermove',e=>{if(!drag)return;const dx=e.clientX-drag.x,dy=e.clientY-drag.y;drag.travel+=Math.abs(dx)+Math.abs(dy);if(drag.travel>3){following=false;x+=dx;y+=dy;dirty=true;canvas.classList.add('drag');render();}drag.x=e.clientX;drag.y=e.clientY;});
canvas.addEventListener('pointerup',e=>{if(drag&&drag.travel<5){const bounds=canvas.getBoundingClientRect();let nearest=14,chosen;for(const train of matches()){const p=project(train.lon,train.lat),distance=Math.hypot(p[0]-(e.clientX-bounds.left),p[1]-(e.clientY-bounds.top));if(distance<nearest){nearest=distance;chosen=train;}}if(chosen)select(chosen.key);}drag=null;canvas.classList.remove('drag');});
canvas.addEventListener('pointercancel',()=>{drag=null;canvas.classList.remove('drag');});
canvas.addEventListener('keydown',e=>{const direction={ArrowLeft:[30,0],ArrowRight:[-30,0],ArrowUp:[0,30],ArrowDown:[0,-30]}[e.key];if(direction){e.preventDefault();following=false;x+=direction[0];y+=direction[1];dirty=true;render();}else if(e.key==='+'||e.key==='='){e.preventDefault();changeZoom(1.35);}else if(e.key==='-'){e.preventDefault();changeZoom(1/1.35);}else if(e.key==='Home'){e.preventDefault();reset();}});
new ResizeObserver(()=>{
  width=canvas.clientWidth;height=canvas.clientHeight;if(!width||!height)return;
  ratio=Math.min(devicePixelRatio||1,2);
  canvas.width=backdrop.width=Math.round(width*ratio);canvas.height=backdrop.height=Math.round(height*ratio);
  dirty=true;render();
}).observe(canvas);
try{
  [network,editions]=await Promise.all([fetchData('network'),fetchData('editions')]);createBorder();await tick();setInterval(tick,3000);
}catch(error){$('source').textContent='Carte indisponible';$('empty').textContent='Le fond ferroviaire n’a pas pu être chargé.';}
