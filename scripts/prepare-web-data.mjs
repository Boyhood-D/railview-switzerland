import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {gunzipSync,gzipSync} from 'node:zlib';
import {join} from 'node:path';
const [source, rail, output] = process.argv.slice(2);
mkdirSync(output,{recursive:true});
const emit=(name,data)=>writeFileSync(join(output,name+'.gz'),gzipSync(JSON.stringify(data)));
const network={b:[],r:[]};
for (const row of gunzipSync(readFileSync(join(source,'desktop/map.gz'))).toString().split('\n')) {
  const [kind,coords]=row.split('\t');
  if(kind==='B'||kind==='R') network[kind.toLowerCase()].push(coords.split(' ').map(Number));
}
emit('network',network);
const editions=[];
for(const year of [2026,2027]){
  const bytes=gunzipSync(readFileSync(join(rail,'Swiss timetable '+year+'.rail')));
  let p=0;
  const int=()=>{const x=bytes.readInt32LE(p);p+=4;return x;};
  const num=()=>{const x=bytes.readDoubleLE(p);p+=8;return x;};
  const str=()=>{let n=0,shift=0,b;do{b=bytes[p++];n+=(b&127)*2**shift;shift+=7;}while(b&128);const x=bytes.toString('utf8',p,p+n);p+=n;return x;};
  const date=()=>{const x=Number((bytes.readBigInt64LE(p)-621355968000000000n)/10000n);p+=8;return new Date(x).toISOString().slice(0,10);};
  if(str()!=='RailView.4') throw Error('Unexpected timetable schema');
  const first=date(),last=date();
  const services=[],serviceIds=new Map();
  function service(key){if(!serviceIds.has(key)){serviceIds.set(key,services.length);services.push(['','',0,{}]);}return serviceIds.get(key);}
  for(let n=int();n--;){const id=service(str()),start=date(),end=date();let mask=0;for(let i=0;i<7;i++)mask|=bytes[p++]<<i;services[id].splice(0,3,start,end,mask);}
  for(let n=int();n--;){const [key,d]=str().split('/');services[service(key)][3][d]=bytes[p++];}
  const stations=[];
  for(let n=int();n--;){str(); const name=str(),platform=str();int();stations.push([name,Math.round(num()*1e6),Math.round(num()*1e6),platform]);}
  const buckets=Array.from({length:8},()=>[]);
  for(let n=int(),id=0;n--;id++){
    str();const line=str(),sid=service(str());str();str();int();str();const number=int(),calls=[];
    for(let m=int();m--;){calls.push(int(),int(),int());int();}
    if(calls.length<6)continue;
    const entry=[id,line,number,sid,calls];
    for(let a=Math.max(0,Math.floor(calls[1]/21600));a<=Math.min(7,Math.floor(calls.at(-1)/21600));a++)buckets[a].push(entry);
  }
  if(p!==bytes.length)throw Error('Timetable length mismatch');
  emit('index-'+year,{services,stations});
  for(let i=0;i<buckets.length;i++) if(buckets[i].length)emit('trips-'+year+'-'+i,buckets[i]);
  editions.push({year,first,last,buckets:buckets.map(b=>b.length)});
  console.log(year,stations.length,first,last,buckets.map(b=>b.length));
}
writeFileSync(join(output,'editions.json'),JSON.stringify(editions));
