using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Text;
using System.Security.Cryptography;
using System.Drawing;
using System.Windows.Forms;
using System.Net;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed class UpdateAsset {
    public string Name,Url,Hash;
}
internal sealed class UpdateRelease {
    public Version Version;
    public string Tag;
    public Dictionary<string,UpdateAsset> Assets=new Dictionary<string,UpdateAsset>(StringComparer.Ordinal);
}
internal sealed class EditorUpdates {
    internal const string Repository="RealTraPStone/Zomboid-Live-Editor";
    internal const string DesktopVersion="0.34";
    internal const string BundledServerVersion="0.21";
    internal const string DesktopAsset="Zomboid-Live-Editor.exe";
    internal const string ServerAsset="ZomboidLiveEditorServer.jar";
    internal const string JavaStartupArgument="-javaagent:"+ServerAsset;
    readonly JavaScriptSerializer json=new JavaScriptSerializer(){MaxJsonLength=Int32.MaxValue};
    WebClient Client(){
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var web=new WebClient(){Encoding=Encoding.UTF8};
        web.Headers[HttpRequestHeader.UserAgent]="Zomboid-Live-Editor/"+DesktopVersion;
        return web;
    }
    internal static Version VersionFromTag(string tag){
        if(!Regex.IsMatch(tag??"",@"^v?\d+\.\d+(?:\.\d+){0,2}$"))throw new FormatException("Ungültige Versionsnummer.");
        var version=new Version(tag.TrimStart('v'));return new Version(version.Major,version.Minor,Math.Max(0,version.Build),Math.Max(0,version.Revision));
    }
    internal UpdateRelease Parse(string raw){
        var root=json.Deserialize<Dictionary<string,object>>(raw);
        if(Convert.ToBoolean(root["draft"])||Convert.ToBoolean(root["prerelease"]))throw new InvalidOperationException("Es ist kein stabiles Release verfügbar.");
        string tag=Convert.ToString(root["tag_name"]);
        var result=new UpdateRelease(){Tag=tag,Version=VersionFromTag(tag)};
        foreach(object entry in (System.Collections.IEnumerable)root["assets"]){
            var asset=(Dictionary<string,object>)entry;
            string name=Convert.ToString(asset["name"]);
            if(name!=DesktopAsset&&name!=ServerAsset&&name!="checksums.sha256")continue;
            string url=Convert.ToString(asset["browser_download_url"]);
            string expected="https://github.com/"+Repository+"/releases/download/"+tag+"/"+name;
            if(!url.Equals(expected,StringComparison.Ordinal))throw new InvalidOperationException("Unzulässige Release-Datei.");
            string hash=null;
            object digest;
            if(asset.TryGetValue("digest",out digest)&&digest!=null){
                string text=Convert.ToString(digest);
                if(Regex.IsMatch(text,@"^sha256:[a-fA-F0-9]{64}$"))hash=text.Substring(7).ToLowerInvariant();
            }
            result.Assets[name]=new UpdateAsset(){Name=name,Url=url,Hash=hash};
        }
        return result;
    }
    internal async Task<UpdateRelease> Latest(){
        string raw;
        using(var web=Client())raw=await web.DownloadStringTaskAsync("https://api.github.com/repos/"+Repository+"/releases/latest");
        var release=Parse(raw);
        if(release.Assets.Values.Any(a=>a.Name!="checksums.sha256"&&a.Hash==null)){
            UpdateAsset checksums;
            if(release.Assets.TryGetValue("checksums.sha256",out checksums)){
                string body;
                using(var web=Client())body=await web.DownloadStringTaskAsync(checksums.Url);
                foreach(string line in body.Split('\n')){
                    var m=Regex.Match(line.Trim(),@"^([a-fA-F0-9]{64})\s+\*?([A-Za-z0-9_.-]+)$");
                    UpdateAsset asset;
                    if(m.Success&&release.Assets.TryGetValue(m.Groups[2].Value,out asset)&&asset.Hash==null)asset.Hash=m.Groups[1].Value.ToLowerInvariant();
                }
            }
        }
        return release;
    }
    internal static string HashFile(string path){using(var input=File.OpenRead(path))using(var sha=SHA256.Create())return String.Concat(sha.ComputeHash(input).Select(b=>b.ToString("x2")));}
    internal static void Verify(string path,string expected){
        if(!Regex.IsMatch(expected??"",@"^[a-fA-F0-9]{64}$")||!HashFile(path).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new IOException("SHA-256 Prüfung fehlgeschlagen.");
    }
    internal async Task Download(UpdateRelease release,string name,string path){
        UpdateAsset asset;
        if(!release.Assets.TryGetValue(name,out asset)||String.IsNullOrEmpty(asset.Hash))throw new IOException("Die Release-Datei oder ihre SHA-256-Prüfsumme fehlt.");
        try{
            using(var web=Client())await web.DownloadFileTaskAsync(asset.Url,path);
            Verify(path,asset.Hash);
        }catch{try{File.Delete(path);}catch{}throw;}
    }
    internal async Task<bool> InstallDesktop(UpdateRelease release){
        if(release.Version<=VersionFromTag(DesktopVersion))return false;
        string target=Assembly.GetExecutingAssembly().Location;
        string stage=target+".update-"+Guid.NewGuid().ToString("N");
        string helper=Path.Combine(Path.GetTempPath(),"ZLE-Updater-"+Guid.NewGuid().ToString("N")+".exe");
        try{
            await Download(release,DesktopAsset,stage);
            Launcher.Extract("UpdateWorker.exe",helper,false);
            string arguments=Process.GetCurrentProcess().Id+" "+Encode(target)+" "+Encode(stage)+" "+release.Assets[DesktopAsset].Hash;
            Process.Start(new ProcessStartInfo(helper,arguments){UseShellExecute=false,CreateNoWindow=true});
            return true;
        }catch{try{File.Delete(stage);}catch{}try{File.Delete(helper);}catch{}throw;}
    }
    static string Encode(string path){return Convert.ToBase64String(Encoding.UTF8.GetBytes(path));}
    internal async Task<string> PrepareServerJar(string destination){
        UpdateRelease release=null;
        try{release=await Latest();}catch(WebException){}
        if(release!=null&&release.Version>=VersionFromTag(DesktopVersion)&&release.Assets.ContainsKey(ServerAsset)){
            await Download(release,ServerAsset,destination);
            return release.Tag;
        }
        Launcher.Extract(ServerAsset,destination,false);
        return "v"+BundledServerVersion+" (mitgeliefert)";
    }
}

internal sealed class ServerInstallForm:Form {
    readonly EditorUpdates updates;
    readonly Func<string,Task<string>> bridge;
    readonly TextBox host=new TextBox(),port=new TextBox(),user=new TextBox(),password=new TextBox(),fingerprint=new TextBox(),folder=new TextBox();
    readonly Label status=new Label();
    readonly Button install=new Button(),export=new Button(),scan=new Button(),checkVersion=new Button(),copyArgument=new Button(),saveSftp=new Button(),deleteSftp=new Button();
    readonly TextBox startupArgument=new TextBox(){ReadOnly=true};
    static readonly string SftpProfileDirectory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZomboidLiveEditor","SftpProfiles");
    static readonly byte[] SftpEntropy=Encoding.UTF8.GetBytes("ZomboidLiveEditor.SftpProfile.v1");
    readonly string profilePath,defaultHost;
    bool busy;
    public ServerInstallForm(EditorUpdates updates,string serverHost,Func<string,Task<string>> bridgeCommand):this(updates,serverHost,bridgeCommand,""){}
    public ServerInstallForm(EditorUpdates updates,string serverHost,Func<string,Task<string>> bridgeCommand,string rconPort){
        this.updates=updates;bridge=bridgeCommand;defaultHost=serverHost;profilePath=SftpProfilePath(serverHost,rconPort);Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);Text="Server-JAR installieren";Size=new Size(740,865);MinimumSize=new Size(660,800);StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(21,27,23);ForeColor=Color.WhiteSmoke;
        var table=new TableLayoutPanel(){Dock=DockStyle.Fill,Padding=new Padding(18),ColumnCount=2,RowCount=10};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,190));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute,128));
        for(int i=0;i<6;i++)table.RowStyles.Add(new RowStyle(SizeType.Absolute,49));table.RowStyles.Add(new RowStyle(SizeType.Absolute,104));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute,108));table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var startup=new TableLayoutPanel(){Dock=DockStyle.Fill,ColumnCount=2,RowCount=3,Margin=new Padding(3,0,3,7)};
        startup.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));startup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,160));startup.RowStyles.Add(new RowStyle(SizeType.Absolute,25));startup.RowStyles.Add(new RowStyle(SizeType.Absolute,50));startup.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var title=new Label(){Text="Java-Startargument",AutoSize=true,Tag="section"};startup.Controls.Add(title,0,0);startup.SetColumnSpan(title,2);
        startupArgument.Text=EditorUpdates.JavaStartupArgument;startupArgument.Dock=DockStyle.Fill;startupArgument.Margin=new Padding(3,10,5,3);startup.Controls.Add(startupArgument,0,1);
        copyArgument.Text="Kopieren";copyArgument.Width=150;copyArgument.Click+=(s,e)=>{try{Clipboard.SetText(startupArgument.Text);status.Text=Localization.T("Java-Startargument kopiert.");}catch{MessageBox.Show(Localization.T("Zwischenablage nicht verfügbar. Markiere das Argument und kopiere es manuell."),Text);}};startup.Controls.Add(copyArgument,1,1);
        var hint=new Label(){Text="In die JVM-Startoptionen einfügen. Die JAR gehört ins Server-Arbeitsverzeichnis.",Dock=DockStyle.Fill,Tag="muted",AutoEllipsis=true};startup.Controls.Add(hint,0,2);startup.SetColumnSpan(hint,2);table.Controls.Add(startup,0,0);table.SetColumnSpan(startup,2);
        Field(table,1,"SFTP-Host",host,serverHost);Field(table,2,"SFTP-Port",port,"22");Field(table,3,"SFTP-Benutzer",user,"");Field(table,4,"SFTP-Passwort",password,"");password.UseSystemPasswordChar=true;
        Field(table,5,"Remote-Verzeichnis",folder,"/");Field(table,6,"SSH-Host-Fingerabdruck",fingerprint,"");
        scan.Text="Fingerabdruck anzeigen";scan.Width=180;scan.Click+=async(s,e)=>await Scan();var tools=new FlowLayoutPanel(){Dock=DockStyle.Fill,WrapContents=false};tools.Controls.Add(scan);checkVersion.Text="Server-Version prüfen";checkVersion.Width=170;tools.Controls.Add(checkVersion);tools.WrapContents=true;checkVersion.Click+=async(s,e)=>await CheckServerVersion();table.Controls.Add(tools,1,7);
        var buttons=new FlowLayoutPanel(){Dock=DockStyle.Fill,WrapContents=true};export.Text="JAR herunterladen";export.Width=155;install.Text="Über SFTP installieren";install.Width=176;buttons.Controls.Add(export);buttons.Controls.Add(install);buttons.SetFlowBreak(install,true);
        saveSftp.Text="SFTP-Daten speichern";saveSftp.Width=200;deleteSftp.Text="SFTP-Daten löschen";deleteSftp.Width=200;buttons.Controls.Add(saveSftp);buttons.Controls.Add(deleteSftp);table.Controls.Add(buttons,0,8);table.SetColumnSpan(buttons,2);
        status.AutoSize=false;status.Dock=DockStyle.Fill;status.Text="Für SFTP werden die SFTP-Zugangsdaten des Servers und WinSCP benötigt. Die JAR kann auch lokal heruntergeladen werden. Nach der SFTP-Installation muss der Dedicated Server neu gestartet werden.";table.Controls.Add(status,0,9);table.SetColumnSpan(status,2);
        Controls.Add(table);
        export.Click+=async(s,e)=>await Export();install.Click+=async(s,e)=>await Install();saveSftp.Click+=(s,e)=>SaveProfile();deleteSftp.Click+=(s,e)=>{if(MessageBox.Show(Localization.T("Gespeicherte SFTP-Daten löschen?"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)DeleteProfile();};LoadProfile();Appearance.Apply(this);
    }
    void Field(TableLayoutPanel table,int row,string name,TextBox input,string value){
        table.Controls.Add(new Label(){Text=name,AutoSize=true,Margin=new Padding(3,9,3,3)},0,row);
        input.Text=value;input.Dock=DockStyle.Fill;input.BackColor=Color.FromArgb(32,40,34);input.ForeColor=Color.WhiteSmoke;input.BorderStyle=BorderStyle.FixedSingle;input.Margin=new Padding(3,7,3,7);table.Controls.Add(input,1,row);
    }
    void Working(bool value){busy=value;install.Enabled=export.Enabled=scan.Enabled=checkVersion.Enabled=saveSftp.Enabled=deleteSftp.Enabled=!value;}
    async Task CheckServerVersion(){
        if(busy)return;Working(true);
        try{
            string response=await bridge("zle1 ping");
            if(!response.StartsWith("ZLE1 OK "))throw new IOException("Keine kompatible Server-Erweiterung erkannt.");
            string decoded=Encoding.UTF8.GetString(Convert.FromBase64String(response.Substring(8)));
            status.Text="Installiert: "+decoded+" | Mitgelieferte JAR: v"+EditorUpdates.BundledServerVersion+". Neueste JAR wird bei Installation über GitHub geprüft.";
        }catch(Exception e){status.Text=e.Message;}
        finally{Working(false);}
    }
    async Task Export(){
        if(busy)return;
        using(var dialog=new SaveFileDialog(){FileName=EditorUpdates.ServerAsset,Filter="Java-Archiv (*.jar)|*.jar",OverwritePrompt=true}){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            Working(true);string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".jar");
            try{status.Text="Lade Server-JAR …";string version=await updates.PrepareServerJar(temp);File.Copy(temp,dialog.FileName,true);status.Text="Server-JAR "+version+" gespeichert.";}
            catch(Exception e){status.Text=e.Message;}
            finally{try{File.Delete(temp);}catch{}Working(false);}
        }
    }
    sealed class SftpOptions {public SftpOptions(){}public string Host,User,Password,Fingerprint,Folder;public int Port;}
    static string SftpProfilePath(string serverHost,string rconPort){
        string key=(serverHost??"").Trim().ToLowerInvariant()+"\n"+(rconPort??"").Trim();
        using(var sha=SHA256.Create())return Path.Combine(SftpProfileDirectory,String.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(key)).Select(b=>b.ToString("x2")))+".dpapi");
    }
    static void WriteProfile(string file,SftpOptions options){
        string json=new JavaScriptSerializer().Serialize(options);
        byte[] encrypted=ProtectedData.Protect(Encoding.UTF8.GetBytes(json),SftpEntropy,DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(file));string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(encrypted,0,encrypted.Length);output.Flush(true);}if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static SftpOptions ReadProfile(string file){
        if(!File.Exists(file))return null;if(new FileInfo(file).Length>65536)throw new IOException("Ungültiges SFTP-Profil.");
        byte[] plain=ProtectedData.Unprotect(File.ReadAllBytes(file),SftpEntropy,DataProtectionScope.CurrentUser);
        var options=new JavaScriptSerializer().Deserialize<SftpOptions>(Encoding.UTF8.GetString(plain));
        if(options==null||options.Port<1||options.Port>65535||String.IsNullOrWhiteSpace(options.Host))throw new IOException("Ungültiges SFTP-Profil.");return options;
    }
    void LoadProfile(){
        try{var saved=ReadProfile(profilePath);if(saved==null)return;host.Text=saved.Host;port.Text=saved.Port.ToString();user.Text=saved.User;password.Text=saved.Password;fingerprint.Text=saved.Fingerprint;folder.Text=saved.Folder;status.Text=Localization.T("Gespeicherte SFTP-Verbindung geladen.");}
        catch{status.Text=Localization.T("SFTP-Profil konnte nicht geladen werden.");}
    }
    void SaveProfile(){
        try{WriteProfile(profilePath,ReadOptions(false));status.Text=Localization.T("SFTP-Daten verschlüsselt gespeichert.");}
        catch(Exception e){status.Text=Localization.T("SFTP-Daten konnten nicht gespeichert werden.")+" "+e.Message;}
    }
    void DeleteProfile(){
        try{File.Delete(profilePath);host.Text=defaultHost;port.Text="22";user.Clear();password.Clear();fingerprint.Clear();folder.Text="/";status.Text=Localization.T("Gespeicherte SFTP-Daten gelöscht.");}
        catch{status.Text=Localization.T("SFTP-Daten konnten nicht gelöscht werden.");}
    }
    SftpOptions ReadOptions(bool requireFingerprint){
        int p;if(!Int32.TryParse(port.Text,out p)||p<1||p>65535)throw new ArgumentException("Ungültiger SFTP-Port.");
        if(String.IsNullOrWhiteSpace(host.Text)||String.IsNullOrWhiteSpace(user.Text)||String.IsNullOrWhiteSpace(password.Text))throw new ArgumentException("SFTP-Host, Benutzer und Passwort eingeben.");
        if(requireFingerprint&&String.IsNullOrWhiteSpace(fingerprint.Text))throw new ArgumentException("Verifizierten SSH-Fingerabdruck eingeben.");
        string remote=folder.Text.Trim().Replace('\\','/');
        if(!remote.StartsWith("/")||remote.Contains("\n")||remote.Contains("\r")||remote.Split('/').Any(x=>x==".."))throw new ArgumentException("Absoluten Remote-Ordner angeben.");
        return new SftpOptions(){Host=host.Text.Trim(),Port=p,User=user.Text.Trim(),Password=password.Text,Fingerprint=fingerprint.Text.Trim(),Folder=remote.TrimEnd('/')+"/"};
    }
    static Assembly WinScp(){
        foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}){
            string dll=Path.Combine(root,"WinSCP","WinSCPnet.dll");
            if(File.Exists(dll))return Assembly.LoadFrom(dll);
        }
        throw new IOException("WinSCP wurde nicht gefunden. Bitte WinSCP installieren oder die JAR lokal herunterladen.");
    }
    static void Set(object obj,string name,object value){obj.GetType().GetProperty(name).SetValue(obj,value,null);}
    static object Call(object obj,string name,params object[] args){
        foreach(var method in obj.GetType().GetMethods()){
            if(method.Name!=name||method.GetParameters().Length!=args.Length)continue;
            var parameters=method.GetParameters();
            if(parameters.Where((p,i)=>args[i]!=null&&!p.ParameterType.IsInstanceOfType(args[i])).Any())continue;
            try{return method.Invoke(obj,args);}catch(TargetInvocationException ex){throw ex.InnerException??ex;}
        }
        throw new MissingMethodException(name);
    }
    static IDisposable Session(SftpOptions options,out object settings){
        var asm=WinScp();var s=Activator.CreateInstance(asm.GetType("WinSCP.Session"));settings=Activator.CreateInstance(asm.GetType("WinSCP.SessionOptions"));
        Set(settings,"Protocol",Enum.Parse(asm.GetType("WinSCP.Protocol"),"Sftp"));Set(settings,"HostName",options.Host);Set(settings,"PortNumber",options.Port);
        Set(settings,"UserName",options.User);Set(settings,"Password",options.Password);
        if(options.Fingerprint.Length>0)Set(settings,"SshHostKeyFingerprint",options.Fingerprint);
        return (IDisposable)s;
    }
    async Task Scan(){
        if(busy)return;
        try{
            var options=ReadOptions(false);Working(true);status.Text="Ermittle SSH-Fingerabdruck …";
            string result=await Task.Run(()=>{object config;using(var session=Session(options,out config))return Convert.ToString(Call(session,"ScanFingerprint",config,"SHA-256"));});
            fingerprint.Text=result;status.Text="Gefundener Fingerabdruck eingetragen. Vor Installation mit der vertrauenswürdigen SSH-Hostangabe abgleichen.";
        }catch(Exception e){status.Text=e.Message;}
        finally{Working(false);}
    }
    async Task Install(){
        if(busy)return;
        try{
            var options=ReadOptions(true);Working(true);status.Text="Lade und prüfe Server-JAR …";
            string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".jar");
            try{
                string version=await updates.PrepareServerJar(temp);
                status.Text="Übertrage Server-JAR "+version+" per SFTP …";
                await Task.Run(()=>Upload(options,temp));
                status.Text="Server-JAR "+version+" installiert. Dedicated Server neu starten. Beim ersten Setup zusätzlich "+EditorUpdates.JavaStartupArgument+" setzen.";
                try{WriteProfile(profilePath,options);status.Text+=" "+Localization.T("SFTP-Daten verschlüsselt gespeichert.");}catch{status.Text+=" "+Localization.T("SFTP-Daten konnten nicht gespeichert werden.");}
            }finally{try{File.Delete(temp);}catch{}}
        }catch(Exception e){status.Text=e.Message;}
        finally{Working(false);}
    }
    static void Upload(SftpOptions options,string local){
        object config;using(var session=Session(options,out config)){
            Call(session,"Open",config);
            string target=options.Folder+EditorUpdates.ServerAsset;
            string suffix=Guid.NewGuid().ToString("N"),stage=target+".new-"+suffix,backup=target+".previous-"+suffix;
            string verify=Path.Combine(Path.GetTempPath(),suffix+".jar");
            bool moved=false;
            try{
                object transfer=Call(session,"PutFiles",local,stage,false,null);Call(transfer,"Check");
                object download=Call(session,"GetFiles",stage,verify,false,null);Call(download,"Check");
                EditorUpdates.Verify(verify,EditorUpdates.HashFile(local));
                if((bool)Call(session,"FileExists",target)){Call(session,"MoveFile",target,backup);moved=true;}
                try{Call(session,"MoveFile",stage,target);}
                catch{if(moved)Call(session,"MoveFile",backup,target);throw;}
            }finally{
                try{if(File.Exists(verify))File.Delete(verify);}catch{}
                try{if((bool)Call(session,"FileExists",stage))Call(session,"RemoveFile",stage);}catch{}
            }
        }
    }
}









