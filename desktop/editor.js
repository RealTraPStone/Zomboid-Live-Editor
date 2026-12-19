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
    let buffer = Buffer.alloc(0), authenticated = false, chunks = [], done = false;
    let idle;
    const deadline = setTimeout(() => finish(new Error('RCON-Zeitlimit erreicht. Bei Änderungen zuerst Ergebnis am Server prüfen.')), 12000);
    function finish(error) {
      if (done) return;
      done = true;
      clearTimeout(deadline);
      clearTimeout(idle);
      socket.destroy();
      if (error) reject(error); else resolve(chunks.join(''));
    }
    socket.on('connect', () => socket.write(packet(1, 3, config.password)));
    socket.on('error', finish);
    socket.on('close', () => { if (!done) finish(new Error('RCON-Verbindung geschlossen.')); });
    socket.on('data', data => {
      buffer = Buffer.concat([buffer, data]);
      while (buffer.length >= 4) {
        const size = buffer.readInt32LE(0);
        if (size < 10 || size > 1024 * 1024) return finish(new Error('Ungültiges RCON-Paket.'));
        if (buffer.length < size + 4) return;
        const id = buffer.readInt32LE(4), type = buffer.readInt32LE(8);
        const value = buffer.subarray(12, size + 2).toString('utf8');
        buffer = buffer.subarray(size + 4);
        if (!authenticated) {
          if (id === -1) return finish(new Error('RCON-Passwort abgelehnt.'));
          if (id === 1 && type === 2) {
            authenticated = true;
            socket.write(packet(2, 2, command));
          }
        } else if (id === 2 && type === 0) {
          chunks.push(value);
          if (chunks.join('').length > 1024 * 1024) return finish(new Error('Antwort zu groß.'));
          clearTimeout(idle);
          idle = setTimeout(() => finish(), 250);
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
      if (typeof a.command !== 'string' || !a.command.trim() || a.command.length > 500 || /[\x00-\x1f\x7f]/.test(a.command)) throw new Error('Ungültiger Befehl.');
      return a.command.trim().replace(/^\//,'');
    default: throw new Error('Unbekannte Aktion.');
  }
}
function config(a) {
  if (typeof a.host !== 'string' || !/^[a-zA-Z0-9.:-]{1,253}$/.test(a.host)) throw new Error('Host/IP ungültig.');
  if (typeof a.password !== 'string' || !a.password || a.password.length > 256 || a.password.includes('\0')) throw new Error('RCON-Passwort eingeben.');
  return {host:a.host, port:integer(a.port,1,65535), password:a.password};
}
const token = crypto.randomBytes(24).toString('hex');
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
const page = fs.readFileSync(path.join(__dirname,'index.html'),'utf8').replace('__TOKEN__',token);
const server = http.createServer(async (req,res) => {
  const send = (status, data) => {
    res.writeHead(status, {'Content-Type':'application/json; charset=utf-8','Cache-Control':'no-store'});
    res.end(JSON.stringify(data));
  };
  if (req.headers.host !== '127.0.0.1:' + server.address().port) return send(403,{error:'Ungültiger Host.'});
  if (req.method === 'GET' && req.url === '/') {
    res.writeHead(200, {'Content-Type':'text/html; charset=utf-8','Cache-Control':'no-store','X-Frame-Options':'DENY','Content-Security-Policy':"default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self'; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'"});
    return res.end(page);
  }
    if(req.url==='/profile' && req.headers['x-editor-token']===token){
    try{
      if(req.method==='GET')return send(200,{profile:loadProfile()});
      if(req.method==='DELETE'){if(fs.existsSync(profileFile))fs.unlinkSync(profileFile);return send(200,{ok:true});}
      if(req.method==='POST'){
        let body='';
        for await(const chunk of req){body+=chunk;if(body.length>8192)throw Error('Anfrage zu groß.')}
        saveProfile(JSON.parse(body));return send(200,{ok:true});
      }
    }catch(e){return send(400,{error:e.message});}
  }
  if (req.method === 'GET' && /^\/asset\/\d+$/.test(req.url)) {
    const asset=assets[Number(req.url.split('/')[2])];
    if(!asset)return send(404,{error:'Icon fehlt.'});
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
      let body='';
      for await(const chunk of req){body+=chunk;if(body.length>8192)throw Error('Anfrage zu groß.')}
      const data=JSON.parse(body);
      if(data.extra && typeof data.extra!=='string')throw Error('Ungültiger Ordner.');
      if(!/^42(?:\.\d+)*$/.test(data.version||''))throw Error('Build-Version ungültig.');
      const worker=new (require('node:worker_threads').Worker)(path.join(__dirname,'catalog.js'),{workerData:data});
      const result=await new Promise((resolve,reject)=>{worker.once('message',resolve);worker.once('error',reject);worker.once('exit',code=>{if(code!==0)reject(Error('Katalogprozess beendet.'))})});
      assets=result.assets;
      send(200,{items:result.items,mods:result.mods,game:result.game,errors:result.errors,skills:result.skills,vehicles:result.vehicles,regions:result.regions});
    }catch(e){send(400,{error:e.message})}
    finally{catalogBusy=false}
    return;
  }
  if (req.method !== 'POST' || req.url !== '/api' || req.headers['x-editor-token'] !== token) return send(403,{error:'Zugriff verweigert.'});
  if (busy || Date.now()-last < 1000) return send(429,{error:'Bitte kurz warten. Nur ein Befehl gleichzeitig.'});
  busy = true;
  try {
    let body = '';
    for await (const chunk of req) {
      body += chunk;
      if (body.length > 8192) throw new Error('Anfrage zu groß.');
    }
    const a = JSON.parse(body);
    const command = build(a);
    const result = await execute(config(a), command);
    send(200,{result,stamp:new Date().toISOString()});
  } catch(e) { send(400,{error:e.message}); }
  finally { busy = false; last = Date.now(); }
});
if (require.main === module) server.listen(0,'127.0.0.1',() => {
  const url = 'http://127.0.0.1:' + server.address().port;
  console.log('Zomboid Live Editor: '+url+'\nZum Beenden dieses Fenster schließen.');
  if (!process.argv.includes('--no-browser')) require('node:child_process').spawn('cmd.exe',['/c','start','',url],{windowsHide:true,stdio:'ignore'}).unref();
});
module.exports = {execute,packet,build};






