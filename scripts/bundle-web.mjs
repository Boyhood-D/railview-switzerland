import {readFileSync,readdirSync,writeFileSync} from 'node:fs';
import {join} from 'node:path';
const [directory, output] = process.argv.slice(2);
const load = file => readFileSync(join(directory,file),'utf8').replace(/^\uFEFF/,'');
const frozen = Object.fromEntries(readdirSync(join(directory,'data')).map(name=>[name,readFileSync(join(directory,'data',name)).toString('base64')]));
const inline = 'const embedded = '+JSON.stringify(frozen)+';\n'+load('app.js').replace(
  "fetch('data/'+name+(name==='editions'?'.json':'.gz'))",
  "Promise.resolve(new Response(Uint8Array.from(atob(embedded[name+(name==='editions'?'.json':'.gz')]), c=>c.charCodeAt(0))))"
);
const html=load('index.html').replace('<link rel="stylesheet" href="app.css">',()=>'<style>'+load('app.css')+'</style>')
  .replace('<script type="module" src="app.js"></script>',()=>'<script type="module">'+inline.replaceAll('</script','<\\/script')+'</script>');
writeFileSync(output,html);
