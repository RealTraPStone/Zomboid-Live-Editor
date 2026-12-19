const http = require('node:http');
const net = require('node:net');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');

function packet(id, type, value) {
  const body = Buffer.from(value, 'utf8');
  const data = Buffer.alloc(body.length + 14);
  data.writeInt32LE(body.length + 10, 0);
  data.writeInt32LE(id, 4);
  data.writeInt32LE(type, 8);
  body.copy(data, 12);
  return data;
}

function execute(config, command) {
  return new Promise((resolve, reject) => {
    const socket = net.createConnection({host: config.host, port: config.port});
    let buffer = Buffer.alloc(0), authenticated = false, chunks = [], responseBytes = 0, done = false;
    let idle;
    const deadline = setTimeout(() => finish(new Error('RCON-Zeitlimit erreicht. Bei Änderungen zuerst Ergebnis am Server prüfen.')), 12000);
    function finish(error) {
      if (done) return;
      done = true;
      clearTimeout(deadline);
      clearTimeout(idle);
      socket.destroy();
      if (error) reject(error); else resolve(Buffer.concat(chunks).toString('utf8'));
    }
    socket.on('connect', () => socket.write(packet(1, 3, config.password)));
    socket.on('error', finish);
    socket.on('close', () => { if (!done) finish(chunks.length && buffer.length === 0 ? undefined : new Error('RCON-Verbindung geschlossen.')); });
    socket.on('data', data => {
      buffer = Buffer.concat([buffer, data]);
      while (buffer.length >= 4) {
        const size = buffer.readInt32LE(0);
        if (size < 10 || size > 1024 * 1024) return finish(new Error('Ungültiges RCON-Paket.'));
        if (buffer.length < size + 4) return;
        const id = buffer.readInt32LE(4), type = buffer.readInt32LE(8);
        if (buffer[size + 2] !== 0 || buffer[size + 3] !== 0) return finish(new Error('Ungültiger RCON-Paketabschluss.'));
        const value = buffer.subarray(12, size + 2);
        buffer = buffer.subarray(size + 4);
        if (!authenticated) {
          if (id === -1) return finish(new Error('RCON-Passwort abgelehnt.'));
          if (id === 1 && type === 2) {
            authenticated = true;
            socket.write(packet(2, 2, command));
          }
        } else if (id === 2 && type === 0) {
          responseBytes += value.length;
          if (responseBytes > 1024 * 1024 || chunks.length >= 4096) return finish(new Error('Antwort zu groß.'));
          chunks.push(value);
          clearTimeout(idle);
          idle = setTimeout(() => { if (buffer.length === 0) finish(); }, 500);
        }
      }
    });
  });
}

function quoted(value, name) {
  if (typeof value !== 'string' || !value.trim() || value.length > 100 || /["\\\x00-\x1f\x7f]/.test(value)) throw new Error(name + ' ist ungültig.');
  return '"' + value.trim() + '"';
}
function identifier(value) {
  if (typeof value !== 'string' || !/^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/.test(value)) throw new Error('ID im Format Base.Axe eingeben.');
  return value;
}
function integer(value, min, max) {
  if (typeof value !== 'number' && (typeof value !== 'string' || !/^-?\d+$/.test(value.trim()))) throw new Error('Ungültige Zahl.');
  const n = Number(value);
  if (!Number.isInteger(n) || n < min || n > max) throw new Error('Zahl außerhalb des erlaubten Bereichs.');
  return n;
}
function build(a) {
  switch(a.action) {
    case 'players': return 'players';
    case 'items': return 'additem ' + quoted(a.player,'Spieler') + ' ' + identifier(a.item) + ' ' + integer(a.count,1,100);
    case 'xp':
      if (!/^[A-Za-z][A-Za-z0-9_]{0,40}$/.test(a.perk || '')) throw new Error('Skill-ID ungültig.');
      return 'addxp ' + quoted(a.player,'Spieler') + ' ' + a.perk + '=' + integer(a.amount,1,10000);
    case 'teleport': return 'teleportplayer ' + quoted(a.player,'Spieler') + ' ' + quoted(a.target,'Zielspieler');
    case 'teleportCoords': return 'teleportto ' + quoted(a.player,'Spieler') + ' ' + integer(a.x,-1000000,1000000) + ',' + integer(a.y,-1000000,1000000) + ',' + integer(a.z,-32,32);
    case 'vehicle': return 'addvehicle ' + quoted(identifier(a.vehicle),'Fahrzeug') + ' ' + quoted(a.player,'Spieler');
    case 'save': return 'save';
    case 'console':
      if (typeof a.command !== 'string' || !a.command.trim() || Buffer.byteLength(a.command) > (a.command.startsWith('zle1 ')?1200:500) || /[\x00-\x1f\x7f]/.test(a.command)) throw new Error('Ungültiger Befehl.');
      return a.command.trim().replace(/^\//,'');
    default: throw new Error('Unbekannte Aktion.');
  }
}
function config(a) {
  if (typeof a.host !== 'string' || !/^[a-zA-Z0-9.:-]{1,253}$/.test(a.host)) throw new Error('Host/IP ungültig.');
  if (typeof a.password !== 'string' || !a.password || a.password.length > 256 || a.password.includes('\0')) throw new Error('RCON-Passwort eingeben.');
  return {host:a.host, port:integer(a.port,1,65535), password:a.password};
}
const nativeMode = process.argv.includes('--no-browser');
const token = nativeMode ? process.env.ZOMBOID_EDITOR_TOKEN : crypto.randomBytes(24).toString('hex');
if (require.main === module && nativeMode && !/^[a-f0-9]{64}$/.test(token || '')) throw new Error('Editor-Token fehlt.');
const profileFile = path.join(process.env.LOCALAPPDATA || require('node:os').homedir(), 'ZomboidLiveEditor', 'connection.dpapi');
function protect(mode, input) {
  const executable = process.env.ZOMBOID_EDITOR_LAUNCHER;
  if(!executable) throw Error('Bitte die EXE-Version zum Speichern verwenden.');
  const result = require('node:child_process').spawnSync(executable, ['--'+mode], {input, encoding:'utf8', windowsHide:true, timeout:5000, maxBuffer:65536});
  if(result.status !== 0 || result.error) throw Error('Windows konnte die Verbindungsdaten nicht verarbeiten.');
  return result.stdout.trim();
}
function loadProfile() {
  if(!fs.existsSync(profileFile)) return null;
  return JSON.parse(protect('unprotect',fs.readFileSync(profileFile,'utf8')));
}
function saveProfile(data) {
  const normalized=config(data);
  const encrypted=protect('protect',JSON.stringify(normalized));
  fs.mkdirSync(path.dirname(profileFile),{recursive:true});
  const temporary=profileFile+'.'+crypto.randomBytes(6).toString('hex')+'.tmp';
  try{fs.writeFileSync(temporary,encrypted,{flag:'wx'});fs.renameSync(temporary,profileFile);}
  finally{if(fs.existsSync(temporary))fs.unlinkSync(temporary);}
}
let busy = false, last = 0, catalogBusy = false, assets = [];
let previewWorker=null,previewSequence=0;
const previewJobs=new Map(),previewCache=new Map();
function renderVehiclePreview(asset){
  if(previewCache.has(asset)){const png=previewCache.get(asset);previewCache.delete(asset);previewCache.set(asset,png);return Promise.resolve(png);}
  if(previewJobs.size>=32)return Promise.resolve(null);
  if(!previewWorker){
    const worker=new (require('node:worker_threads').Worker)(path.join(__dirname,'vehicle-preview.js'),{resourceLimits:{maxOldGenerationSizeMb:256}});previewWorker=worker;
    worker.on('message',message=>{const job=previewJobs.get(message.id);if(!job)return;previewJobs.delete(message.id);clearTimeout(job.timer);if(message.error){job.resolve(null);return;}const png=Buffer.from(message.png);if(png.length<1024*1024){previewCache.set(job.asset,png);while(previewCache.size>100)previewCache.delete(previewCache.keys().next().value);job.resolve(png);}else job.resolve(null);});
    const stop=()=>{if(previewWorker!==worker)return;previewWorker=null;for(const job of previewJobs.values()){clearTimeout(job.timer);job.resolve(null);}previewJobs.clear();};
    worker.on('error',stop);worker.on('exit',stop);
  }
  return new Promise(resolve=>{
    const id=++previewSequence;
    const timer=setTimeout(()=>{if(previewWorker){previewWorker.terminate();}for(const job of previewJobs.values()){clearTimeout(job.timer);job.resolve(null);}previewJobs.clear();previewWorker=null;},8000);
    previewJobs.set(id,{resolve,timer,asset});previewWorker.postMessage({id,descriptor:asset.preview});
  });
}
const page = nativeMode ? '' : fs.readFileSync(path.join(__dirname,'index.html'),'utf8');
async function readJson(req) {
  const chunks=[]; let size=0;
  for await (const chunk of req) {
    size+=chunk.length;
    if(size>8192)throw Error('Anfrage zu groß.');
    chunks.push(chunk);
  }
  const value=JSON.parse(Buffer.concat(chunks).toString('utf8'));
  if (!value || typeof value!=='object' || Array.isArray(value))throw Error('Ungültige Anfrage.');
  return value;
}
const server = http.createServer(async (req,res) => {
  const send = (status, data) => {
    res.writeHead(status, {'Content-Type':'application/json; charset=utf-8','Cache-Control':'no-store'});
    res.end(JSON.stringify(data));
  };
  if (req.headers.host !== '127.0.0.1:' + server.address().port) return send(403,{error:'Ungültiger Host.'});
  if (req.method === 'GET' && req.url === '/') {
    if (nativeMode) return send(403,{error:'Zugriff verweigert.'});
    res.writeHead(200, {'Content-Type':'text/html; charset=utf-8','Cache-Control':'no-store','Referrer-Policy':'no-referrer','X-Frame-Options':'DENY','Content-Security-Policy':"default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self'; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'"});
    return res.end(page);
  }
    if(req.url==='/profile' && req.headers['x-editor-token']===token){
    try{
      if(req.method==='GET')return send(200,{profile:loadProfile()});
      if(req.method==='DELETE'){if(fs.existsSync(profileFile))fs.unlinkSync(profileFile);return send(200,{ok:true});}
      if(req.method==='POST'){
        saveProfile(await readJson(req));return send(200,{ok:true});
      }
    }catch(e){return send(400,{error:e.message});}
  }
  if (req.method === 'GET' && /^\/asset\/\d+(?:\?token=[a-f0-9]+)?$/.test(req.url)) {
    const assetUrl=new URL(req.url,'http://127.0.0.1');
    if(req.headers['x-editor-token']!==token && (nativeMode||assetUrl.searchParams.get('token')!==token))return send(403,{error:'Zugriff verweigert.'});
    const asset=assets[Number(assetUrl.pathname.split('/')[2])];
    if(!asset)return send(404,{error:'Icon fehlt.'});
    if(asset.preview){try{const png=await renderVehiclePreview(asset);if(png){res.writeHead(200,{'Content-Type':'image/png','Cache-Control':'no-store'});return res.end(png);}}catch{/* Use the locally available vehicle diagram or skin. */}}
    if(!asset.file)return send(404,{error:'Icon fehlt.'});
    res.writeHead(200,{'Content-Type':'image/png','Cache-Control':'no-store'});
    const options=asset.length?{start:asset.offset,end:asset.offset+asset.length-1}:{};
    const stream=fs.createReadStream(asset.file,options);
    stream.on('error',()=>res.destroy());stream.pipe(res);return;
  }
  if(req.method==='GET' && req.url==='/gameinfo' && req.headers['x-editor-token']===token){
    try{return send(200,require('./catalog').gameInfo());}catch(e){return send(400,{error:e.message});}
  }
  if(req.method==='POST' && req.url==='/catalog' && req.headers['x-editor-token']===token){
    if(catalogBusy)return send(429,{error:'Katalog wird bereits geladen.'});
    catalogBusy=true;
    try{
      const data=await readJson(req);
      if(data.extra && typeof data.extra!=='string')throw Error('Ungültiger Ordner.');
      if(!/^42(?:\.\d+)*$/.test(data.version||''))throw Error('Build-Version ungültig.');
      const worker=new (require('node:worker_threads').Worker)(path.join(__dirname,'catalog.js'),{workerData:data,resourceLimits:{maxOldGenerationSizeMb:256}});
      const result=await new Promise((resolve,reject)=>{
        const timer=setTimeout(()=>{worker.terminate();reject(Error('Katalog-Zeitlimit erreicht.'));},120000);
        worker.once('message',value=>{clearTimeout(timer);resolve(value);});
        worker.once('error',error=>{clearTimeout(timer);reject(error);});
        worker.once('exit',()=>{clearTimeout(timer);reject(Error('Katalogprozess beendet.'));});
      });
      assets=result.assets;
      previewCache.clear();
      send(200,{items:result.items,mods:result.mods,game:result.game,errors:result.errors,skills:result.skills,vehicles:result.vehicles,regions:result.regions});
    }catch(e){send(400,{error:e.message})}
    finally{catalogBusy=false}
    return;
  }
  if (req.method !== 'POST' || req.url !== '/api' || req.headers['x-editor-token'] !== token) return send(403,{error:'Zugriff verweigert.'});
  if (busy || Date.now()-last < 1000) return send(429,{error:'Bitte kurz warten. Nur ein Befehl gleichzeitig.'});
  busy = true;
  try {
    const a = await readJson(req);
    const command = build(a);
    const result = await execute(config(a), command);
    send(200,{result,stamp:new Date().toISOString()});
  } catch(e) { send(400,{error:e.message}); }
  finally { busy = false; last = Date.now(); }
});
server.requestTimeout=15000;
server.headersTimeout=10000;
server.maxHeadersCount=40;
if (require.main === module) server.listen(0,'127.0.0.1',() => {
  const url = 'http://127.0.0.1:' + server.address().port;
  console.log('Zomboid Live Editor: '+url+'\nZum Beenden dieses Fenster schließen.');
  if(nativeMode){process.stdin.resume();process.stdin.on('end',()=>process.exit(0));}
  if (!nativeMode) require('node:child_process').spawn('cmd.exe',['/c','start','',url+'#'+token],{windowsHide:true,stdio:'ignore'}).unref();
});
module.exports = {execute,packet,build};






