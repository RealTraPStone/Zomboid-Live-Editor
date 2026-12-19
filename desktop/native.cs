using System;
using System.IO;
using System.IO.Compression;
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

internal static class Launcher {
    [STAThread] static int Main(string[] args) {
        try {
            if(args.Length == 1 && (args[0]=="--protect" || args[0]=="--unprotect")) {
                string input; using(var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))input=reader.ReadToEnd(); using(var writer=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false))){
                if(args[0]=="--protect") writer.Write(Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(input), null, DataProtectionScope.CurrentUser)));
                else writer.Write(Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(input), null, DataProtectionScope.CurrentUser))); }
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new EditorForm());
            return 0;
        } catch(Exception error) {MessageBox.Show(error.Message,"Zomboid Live Editor");return 1;}
    }
    public static void Extract(string name,string destination,bool compressed) {
        using(Stream source=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(Stream target=File.Create(destination)) {
            if(compressed) {using(var gzip=new GZipStream(source,CompressionMode.Decompress))gzip.CopyTo(target);}
            else source.CopyTo(target);
        }
    }
}
internal class EditorForm:Form {
    readonly Color bg=Color.FromArgb(21,27,23), panel=Color.FromArgb(32,40,34), fg=Color.FromArgb(233,237,229), accent=Color.FromArgb(181,212,138);
    readonly JavaScriptSerializer json=new JavaScriptSerializer(){MaxJsonLength=Int32.MaxValue};
    readonly EditorUpdates updates=new EditorUpdates();
    readonly Dictionary<string,TextBox> fields=new Dictionary<string,TextBox>();
    readonly Dictionary<int,Bitmap> pages=new Dictionary<int,Bitmap>();
    readonly ListView catalog=new ListView();
    readonly ImageList icons=new ImageList(){ImageSize=new Size(40,40),ColorDepth=ColorDepth.Depth32Bit};
    readonly ComboBox mods=new ComboBox();
    readonly ListBox players=new ListBox();
    readonly TextBox log=new TextBox();
    readonly Label status=new Label(), count=new Label();
    readonly Button prev=new Button(), next=new Button();
    List<Dictionary<string,object>> items=new List<Dictionary<string,object>>();
    int currentPage=0, generation=0;
    string url, token, runtime;
    Process child;
    bool working, scanning;
    public EditorForm(){
        Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);Text="Zomboid Live Editor  •  v0.14"; Width=1230;Height=830;MinimumSize=new Size(1000,700);StartPosition=FormStartPosition.CenterScreen;BackColor=bg;ForeColor=fg;Font=new Font("Segoe UI",10);
        var header=new Panel(){Dock=DockStyle.Top,Height=66,BackColor=panel,Padding=new Padding(20,12,20,8)};
        var title=new Label(){Text="Zomboid Live Editor",Font=new Font("Segoe UI",20,FontStyle.Bold),AutoSize=true,Location=new Point(20,12),ForeColor=fg};header.Controls.Add(title);
        status.Text="Startet …";status.ForeColor=accent;status.Dock=DockStyle.Right;status.TextAlign=ContentAlignment.MiddleRight;status.Width=180;header.Controls.Add(status);
        var updateButtons=new FlowLayoutPanel(){Dock=DockStyle.Right,Width=340,WrapContents=false,Padding=new Padding(5,3,0,0)};
        Action(updateButtons,"Updates überprüfen",CheckAndInstallUpdate,153);
        Action(updateButtons,"Server-JAR installieren",async()=>{using(var dialog=new ServerInstallForm(updates,fields["host"].Text.Trim(),BridgeCommand))dialog.ShowDialog(this);await Task.FromResult(0);},165);
        header.Controls.Add(updateButtons);Controls.Add(header);
        var body=new SplitContainer(){Size=new Size(1200,700),Dock=DockStyle.Fill,SplitterDistance=305,FixedPanel=FixedPanel.Panel1,BackColor=bg};Controls.Add(body);body.BringToFront();
        var left=new FlowLayoutPanel(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(16),BackColor=panel};body.Panel1.Controls.Add(left);
        Heading(left,"Serververbindung");Field(left,"host","Server-IP / Host","127.0.0.1",252);Field(left,"port","RCON-Port","27015",252);Field(left,"password","RCON-Passwort","",252).UseSystemPasswordChar=true;
        Action(left,"Verbinden & Spieler laden",async()=>await Run("players"),252);
        Action(left,"Verbindung speichern",async()=>await Profile("POST"),252);
        Action(left,"Gespeicherte Daten löschen",async()=>await Profile("DELETE"),252);
        Heading(left,"Online-Spieler");
        players.Width=252;players.Height=120;players.BackColor=bg;players.ForeColor=fg;players.BorderStyle=BorderStyle.FixedSingle;players.SelectedIndexChanged+=(s,e)=>{if(players.SelectedItem!=null)fields["player"].Text=players.SelectedItem.ToString();};left.Controls.Add(players);
        Field(left,"player","Ausgewählter Spieler","",252);
                Action(left,"Gespeicherte Charaktere",async()=>{using(var dialog=new SavedPlayersForm(this,BridgeCommand))dialog.ShowDialog(this);await Task.FromResult(0);},252);
        Action(left,"Spieler live bearbeiten",async()=>{if(String.IsNullOrWhiteSpace(fields["player"].Text)){Write("Spieler auswählen.");return;}using(var dialog=new LivePlayerForm(this,fields["player"].Text.Trim(),BridgeCommand))dialog.ShowDialog(this);await Task.FromResult(0);},252);Action(left,"Spielstand speichern",async()=>{if(Confirm("Spielstand speichern?"))await Run("save");},252);
        var right=new TableLayoutPanel(){Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=3};right.RowStyles.Add(new RowStyle(SizeType.Absolute,330));right.RowStyles.Add(new RowStyle(SizeType.Absolute,215));right.RowStyles.Add(new RowStyle(SizeType.Percent,100));body.Panel2.Controls.Add(right);
        var itemPanel=new TableLayoutPanel(){Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,BackColor=panel,Padding=new Padding(12)};itemPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,42));itemPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,38));itemPanel.RowStyles.Add(new RowStyle(SizeType.Percent,100));itemPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,36));right.Controls.Add(itemPanel,0,0);
        var top=Row();top.Controls.Add(new Label(){Text="Item-Katalog",AutoSize=true,Font=new Font("Segoe UI",14,FontStyle.Bold),Margin=new Padding(3,8,15,0)});Action(top,"Katalog laden",LoadCatalog,125);FieldInline(top,"version","42.99",75);FieldInline(top,"extra","",225).Text="";itemPanel.Controls.Add(top,0,0);
        var filters=Row();FieldInline(filters,"search","",270).TextChanged+=(s,e)=>{currentPage=0;RenderCatalog();};mods.Width=220;mods.DropDownStyle=ComboBoxStyle.DropDownList;mods.Items.Add("Grundspiel");mods.Items.Add("Alle Mods");mods.SelectedIndex=0;mods.SelectedIndexChanged+=(s,e)=>{currentPage=0;RenderCatalog();};filters.Controls.Add(mods);var hint=new Label(){Text="Suche nach Item, ID, Mod",AutoSize=true,Margin=new Padding(6,7,0,0)};filters.Controls.Add(hint);itemPanel.Controls.Add(filters,0,1);
        catalog.Dock=DockStyle.Fill;catalog.View=View.Details;catalog.FullRowSelect=true;catalog.HideSelection=false;catalog.MultiSelect=false;catalog.BackColor=bg;catalog.ForeColor=fg;catalog.BorderStyle=BorderStyle.None;catalog.SmallImageList=icons;catalog.Columns.Add("Item",260);catalog.Columns.Add("Mod",190);catalog.Columns.Add("Kategorie",145);catalog.Columns.Add("ID",260);catalog.SelectedIndexChanged+=(s,e)=>{if(catalog.SelectedItems.Count>0)fields["item"].Text=(string)catalog.SelectedItems[0].Tag;};itemPanel.Controls.Add(catalog,0,2);
        var paging=Row();StyleButton(prev,"Zurück",90);StyleButton(next,"Weiter",90);prev.Click+=(s,e)=>{currentPage--;RenderCatalog();};next.Click+=(s,e)=>{currentPage++;RenderCatalog();};paging.Controls.Add(prev);paging.Controls.Add(next);count.AutoSize=true;count.Margin=new Padding(8,7,0,0);paging.Controls.Add(count);itemPanel.Controls.Add(paging,0,3);
        var actions=new TableLayoutPanel(){Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,BackColor=panel,Padding=new Padding(8)};for(int i=0;i<4;i++)actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
        right.Controls.Add(actions,0,1);
        var a=Box(actions,0);Heading(a,"Item vergeben");Field(a,"item","Item-ID","Base.Axe",150);Field(a,"count","Anzahl","1",150);Action(a,"Vergeben",async()=>await Run("items"),150);
        a=Box(actions,1);Heading(a,"Fähigkeiten");Field(a,"perk","Skill-ID","Woodwork",150);Field(a,"amount","XP","100",150);Action(a,"XP vergeben",async()=>await Run("xp"),150);
        a=Box(actions,2);Heading(a,"Teleportieren");Field(a,"target","Zielspieler","",150);Action(a,"Teleportieren",async()=>{if(Confirm("Spieler teleportieren?"))await Run("teleport");},150);
        a=Box(actions,3);Heading(a,"Fahrzeuge");Field(a,"vehicle","Fahrzeug-ID","Base.VanAmbulance",150);Action(a,"Spawnen",async()=>{if(Confirm("Fahrzeug erzeugen?"))await Run("vehicle");},150);
        var console=new TableLayoutPanel(){Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,BackColor=panel,Padding=new Padding(8)};console.RowStyles.Add(new RowStyle(SizeType.Absolute,38));console.RowStyles.Add(new RowStyle(SizeType.Percent,100));var command=Row();FieldInline(command,"command","",420);Action(command,"RCON senden",async()=>{if(Confirm("Befehl ausführen?"))await Run("console");},125);console.Controls.Add(command,0,0);log.Dock=DockStyle.Fill;log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.BackColor=bg;log.ForeColor=fg;log.BorderStyle=BorderStyle.None;log.Font=new Font("Consolas",10);console.Controls.Add(log,0,1);right.Controls.Add(console,0,2);
        RenderCatalog();Shown+=async(s,e)=>await Start();FormClosing+=(s,e)=>Stop();
    }
    FlowLayoutPanel Row(){return new FlowLayoutPanel(){Dock=DockStyle.Fill,WrapContents=false,BackColor=panel,Margin=new Padding(0)};}
    FlowLayoutPanel Box(TableLayoutPanel parent,int col){var b=new FlowLayoutPanel(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=new Padding(4)};parent.Controls.Add(b,col,0);return b;}
    void Heading(Control p,string text){p.Controls.Add(new Label(){Text=text,AutoSize=true,Font=new Font("Segoe UI",11,FontStyle.Bold),ForeColor=fg,Margin=new Padding(3,5,3,4)});}
    TextBox Field(Control p,string name,string label,string value,int width){p.Controls.Add(new Label(){Text=label,AutoSize=true,ForeColor=Color.Silver,Margin=new Padding(3,2,3,0)});return FieldInline(p,name,value,width);}
    TextBox FieldInline(Control p,string name,string value,int width){var t=new TextBox(){Text=value,Width=width,BackColor=bg,ForeColor=fg,BorderStyle=BorderStyle.FixedSingle,Margin=new Padding(3,3,3,4)};fields[name]=t;p.Controls.Add(t);return t;}
    void StyleButton(Button b,string text,int width){b.Text=text;b.Width=width;b.Height=31;b.BackColor=accent;b.ForeColor=Color.FromArgb(24,33,22);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.Margin=new Padding(3,3,3,4);}
    void Action(Control p,string text,Func<Task> run,int width){var b=new Button();StyleButton(b,text,width);b.Click+=async(s,e)=>{b.Enabled=false;try{await run();}catch(Exception ex){Write(ex.Message);}finally{if(!b.IsDisposed)b.Enabled=true;}};p.Controls.Add(b);}
    bool Confirm(string message){return MessageBox.Show(message,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;}
    void Write(string s){if(IsDisposed)return;log.AppendText("["+DateTime.Now.ToString("HH:mm:ss")+"] "+s+Environment.NewLine);}
    async Task CheckAndInstallUpdate(){
        if(working){Write("Bitte laufende Serveranfrage beenden.");return;}
        try{
            Write("Prüfe GitHub auf neue Versionen …");
            var release=await updates.Latest();
            if(release.Version<=EditorUpdates.VersionFromTag(EditorUpdates.DesktopVersion)){
                Write("Editor ist aktuell ("+EditorUpdates.DesktopVersion+").");
                MessageBox.Show("Der Editor ist auf dem neuesten Stand.",Text);return;
            }
            Write("Lade "+release.Tag+" und prüfe SHA-256 …");
            if(await updates.InstallDesktop(release)){Write("Update geprüft. Programm wird neu gestartet.");Close();}
        }catch(Exception e){Write("Update: "+e.Message);MessageBox.Show("Update nicht möglich: "+e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}
    }
    async Task StartupUpdateCheck(){
        try{
            var latest=await updates.Latest();
            if(!IsDisposed&&latest.Version>EditorUpdates.VersionFromTag(EditorUpdates.DesktopVersion))Write("Update "+latest.Tag+" verfügbar. Klicke auf Updates überprüfen.");
        }catch{}
    }
    async Task Start(){
        try{
            runtime=Path.Combine(Path.GetTempPath(),"ZomboidEditor-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(runtime);
            await Task.Run(()=>{foreach(string file in new[]{"editor.js","catalog.js","index.html"})Launcher.Extract(file,Path.Combine(runtime,file),false);Launcher.Extract("node.exe.gz",Path.Combine(runtime,"node.exe"),true);});
            var info=new ProcessStartInfo(Path.Combine(runtime,"node.exe"),"editor.js --no-browser"){WorkingDirectory=runtime,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            info.EnvironmentVariables["ZOMBOID_EDITOR_LAUNCHER"]=Assembly.GetExecutingAssembly().Location;child=Process.Start(info);
            string line=await child.StandardOutput.ReadLineAsync();if(line==null||!line.Contains("http://"))throw new Exception("Lokaler Editor konnte nicht gestartet werden.");
            url=line.Substring(line.IndexOf("http://")).Trim();using(var web=new WebClient()){web.Encoding=Encoding.UTF8;string page=await web.DownloadStringTaskAsync(url+"/");token=Regex.Match(page,"const token='([a-f0-9]+)'").Groups[1].Value;}
            status.Text="Bereit";await Profile("GET");var updateCheck=StartupUpdateCheck();try{await LoadCatalog();}catch(Exception catalogError){Write("Katalog: "+catalogError.Message);}
        }catch(Exception e){status.Text="Start fehlgeschlagen";Write(e.Message);}
    }
    void Stop(){try{if(child!=null&&!child.HasExited){child.Kill();child.WaitForExit(2000);}}catch{}try{if(runtime!=null)Directory.Delete(runtime,true);}catch{}foreach(var p in pages.Values)p.Dispose();}
    async Task<Dictionary<string,object>> Request(string endpoint,string method,object data=null){
        if(url==null||token==null)throw new Exception("Editor startet noch.");
        using(var web=new WebClient()){web.Encoding=Encoding.UTF8;web.Headers["X-Editor-Token"]=token;web.Headers[HttpRequestHeader.ContentType]="application/json";try{string reply=method=="GET"?await web.DownloadStringTaskAsync(url+endpoint):await web.UploadStringTaskAsync(url+endpoint,method,data==null?"":json.Serialize(data));return json.Deserialize<Dictionary<string,object>>(reply);}catch(WebException e){if(e.Response!=null){using(var reader=new StreamReader(e.Response.GetResponseStream())){var err=json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());throw new Exception(Convert.ToString(err["error"]));}}throw;}}
    }
    Dictionary<string,object> Values(){return fields.ToDictionary(x=>x.Key,x=>(object)x.Value.Text);}
    async Task Profile(string method){var r=await Request("/profile",method,method=="POST"?Values():null);if(method=="GET"&&r.ContainsKey("profile")&&r["profile"]!=null){var p=(Dictionary<string,object>)r["profile"];foreach(string k in new[]{"host","port","password"})fields[k].Text=Convert.ToString(p[k]);Write("Gespeicherte Verbindung geladen.");}else if(method=="POST")Write("Verbindung verschlüsselt gespeichert.");else if(method=="DELETE"){fields["password"].Clear();Write("Gespeicherte Verbindung gelöscht.");}}
    async Task<string> BridgeCommand(string command){
        var values=Values();values["action"]="console";values["command"]=command;
        var reply=await Request("/api","POST",values);
        return Convert.ToString(reply["result"]);
    }
    async Task Run(string action){if(working)return;working=true;status.Text="RCON-Anfrage läuft …";try{var values=Values();values["action"]=action;var r=await Request("/api","POST",values);string result=Convert.ToString(r["result"]);Write(result);status.Text="RCON antwortet";if(action=="players"){players.Items.Clear();foreach(string l in result.Split('\n'))if(l.Trim().StartsWith("-"))players.Items.Add(l.Trim().Substring(1).Trim());}}catch(Exception e){status.Text="RCON-Fehler";Write(e.Message);}await Task.Delay(1100);working=false;}
    async Task LoadCatalog(){if(scanning)return;scanning=true;try{count.Text="Katalog wird lokal geladen …";var r=await Request("/catalog","POST",new {extra=fields["extra"].Text,version=fields["version"].Text});generation++;foreach(var p in pages.Values)p.Dispose();pages.Clear();items=((System.Collections.IEnumerable)r["items"]).Cast<Dictionary<string,object>>().ToList();string selected=mods.SelectedItem==null?"Grundspiel":mods.SelectedItem.ToString();mods.Items.Clear();mods.Items.Add("Grundspiel");mods.Items.Add("Alle Mods");foreach(string m in items.Select(i=>Convert.ToString(i["mod"])).Distinct().Where(x=>x!="Grundspiel").OrderBy(x=>x))mods.Items.Add(m);mods.SelectedItem=mods.Items.Contains(selected)?selected:"Grundspiel";currentPage=0;RenderCatalog();Write(items.Count(i=>V(i,"mod")=="Grundspiel")+" Grundspiel-Items und "+items.Count(i=>V(i,"mod")!="Grundspiel")+" Mod-Item-Einträge lokal geladen.");}finally{scanning=false;}}
    internal static string V(Dictionary<string,object> item,string key){return Convert.ToString(item[key]);}
    internal List<Dictionary<string,object>> CatalogItems(){return items.ToList();}
    internal Dictionary<string,object> FindCatalogItem(string id,string name){
        var matches=items.Where(i=>V(i,"id").Equals(id,StringComparison.OrdinalIgnoreCase)&&i.ContainsKey("image")&&i["image"]!=null).ToList();
        return matches.FirstOrDefault(i=>V(i,"name").Equals(name,StringComparison.OrdinalIgnoreCase))??matches.FirstOrDefault(i=>V(i,"mod")=="Grundspiel")??matches.FirstOrDefault();
    }
    internal async Task<Bitmap> CatalogIcon(Dictionary<string,object> item){
        if(item==null||!item.ContainsKey("image")||item["image"]==null||url==null)return null;
        var img=(Dictionary<string,object>)item["image"];int asset=Convert.ToInt32(img["asset"]);
        try{
            if(!pages.ContainsKey(asset)){
                using(var web=new WebClient()){
                    byte[] raw=await web.DownloadDataTaskAsync(url+"/asset/"+asset);
                    if(IsDisposed)return null;
                    if(!pages.ContainsKey(asset)){using(var mem=new MemoryStream(raw))using(var bitmap=new Bitmap(mem))pages[asset]=new Bitmap(bitmap);}
                }
            }
            Bitmap atlas=pages[asset];
            Rectangle source=img.ContainsKey("w")?new Rectangle(Convert.ToInt32(img["x"]),Convert.ToInt32(img["y"]),Convert.ToInt32(img["w"]),Convert.ToInt32(img["h"])):new Rectangle(0,0,atlas.Width,atlas.Height);
            if(source.Width<=0||source.Height<=0)return null;
            var icon=new Bitmap(40,40);
            using(var g=Graphics.FromImage(icon)){
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                float scale=Math.Min(38f/source.Width,38f/source.Height);
                int w=Math.Max(1,(int)(source.Width*scale)),h=Math.Max(1,(int)(source.Height*scale));
                g.DrawImage(atlas,new Rectangle((40-w)/2,(40-h)/2,w,h),source,GraphicsUnit.Pixel);
            }
            return icon;
        }catch{return null;}
    }
    async void RenderCatalog(){
        int ticket=++generation;string q=fields.ContainsKey("search")?fields["search"].Text.ToLowerInvariant():"";string selected=mods.SelectedItem==null?"Alle Mods":mods.SelectedItem.ToString();
        var filtered=items.Where(i=>(selected=="Alle Mods"||V(i,"mod")==selected)&&(q==""||(V(i,"name")+" "+V(i,"id")+" "+V(i,"category")+" "+V(i,"mod")).ToLowerInvariant().Contains(q))).ToList();
        int max=Math.Max(0,(filtered.Count-1)/40);currentPage=Math.Max(0,Math.Min(max,currentPage));count.Text=filtered.Count+" Items  |  Seite "+(currentPage+1)+"/"+(max+1);prev.Enabled=currentPage>0;next.Enabled=currentPage<max;
        catalog.BeginUpdate();catalog.Items.Clear();icons.Images.Clear();var page=filtered.Skip(currentPage*40).Take(40).ToList();foreach(var i in page){var row=new ListViewItem(V(i,"name"));row.Tag=V(i,"id");row.SubItems.Add(V(i,"mod"));row.SubItems.Add(V(i,"category"));row.SubItems.Add(V(i,"id"));catalog.Items.Add(row);}catalog.EndUpdate();
        for(int n=0;n<page.Count;n++){
            if(ticket!=generation||IsDisposed)return;
            using(var icon=await CatalogIcon(page[n])){
                if(ticket!=generation||IsDisposed)return;
                if(icon!=null){icons.Images.Add(icon);catalog.Items[n].ImageIndex=icons.Images.Count-1;}
            }
        }
    }
}

internal sealed class LivePlayerForm : Form {
    readonly string player;
    readonly EditorForm editor;
    readonly ImageList inventoryIcons=new ImageList(){ImageSize=new Size(40,40),ColorDepth=ColorDepth.Depth32Bit};
    int iconGeneration;
    readonly Func<string,Task<string>> bridge;
    readonly ListView list=new ListView();
    readonly ComboBox kind=new ComboBox();
    readonly TextBox value=new TextBox();
    readonly Label valueLabel=new Label(){Text="Neuer Wert",AutoSize=true,Margin=new Padding(3,8,3,3)};
    bool populatingTraits,traitCheckPending;
    readonly CheckBox removeNegatives=new CheckBox(){Text="Negative Traits entfernen",Checked=true,AutoSize=true,Margin=new Padding(8,7,3,3)};

    readonly Label message=new Label(), pageLabel=new Label();
    readonly Button apply=new Button(), remove=new Button(), heal=new Button(), add=new Button(), bulk=new Button(), savePlayer=new Button(), previous=new Button(), next=new Button();
    bool busy;
    int offset;
    public LivePlayerForm(EditorForm parent,string name,Func<string,Task<string>> command,string display=null){
        Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);editor=parent;player=name;bridge=command;Text=(player.StartsWith("@")?"Offline-Charakter bearbeiten – ":"Live-Spieler bearbeiten – ")+(display??player);Size=new Size(1010,680);MinimumSize=new Size(780,520);StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(21,27,23);ForeColor=Color.WhiteSmoke;
        var top=new FlowLayoutPanel(){Dock=DockStyle.Top,Height=46,Padding=new Padding(8),WrapContents=true};
        kind.DropDownStyle=ComboBoxStyle.DropDownList;kind.Items.AddRange(new object[]{"Inventar","Skills","Traits","Gesundheit"});kind.SelectedIndex=0;kind.Width=170;top.Controls.Add(kind);Button load=new Button(){Text="Daten laden",Width=110,Height=29};top.Controls.Add(load);pageLabel.Text="Seite 1";pageLabel.AutoSize=true;top.Controls.Add(pageLabel);previous.Text="‹";next.Text="›";previous.Width=40;next.Width=40;top.Controls.Add(previous);top.Controls.Add(next);savePlayer.Text="Spieler speichern";savePlayer.Width=145;savePlayer.Visible=!player.StartsWith("@");top.Controls.Add(savePlayer);

        list.Dock=DockStyle.Fill;list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.BackColor=Color.FromArgb(28,36,30);list.ForeColor=Color.WhiteSmoke;list.HideSelection=false;
        var bottom=new FlowLayoutPanel(){Dock=DockStyle.Bottom,Height=94,Padding=new Padding(8),WrapContents=true};bottom.Controls.Add(valueLabel);value.Width=105;bottom.Controls.Add(value);apply.Text="Anwenden";apply.Width=125;remove.Text="Item entfernen";remove.Width=125;heal.Text="Ganzkörper heilen";heal.Width=145;bottom.Controls.Add(apply);bottom.Controls.Add(remove);add.Text="Item hinzufügen";add.Width=130;bottom.Controls.Add(add);bottom.Controls.Add(heal);bulk.Width=180;bulk.Height=30;bottom.Controls.Add(bulk);bottom.Controls.Add(removeNegatives);bottom.SetFlowBreak(removeNegatives,true);message.AutoSize=true;message.MaximumSize=new Size(800,0);message.Text=player.StartsWith("@")?"Offline-Änderungen werden im gespeicherten Charakter hinterlegt. Der Spieler muss offline bleiben.":"Anfragen laufen über die bestehende RCON-Verbindung.";bottom.Controls.Add(message);
        Controls.Add(list);Controls.Add(bottom);Controls.Add(top);
        savePlayer.Click+=async(s,e)=>{
            if(busy)return;busy=true;savePlayer.Enabled=false;
            try{
                var result=await Send("savePlayer","","");
                message.Text="Spielerspeicherung an Server übergeben. "+String.Join(" ",result);
            }catch(Exception error){message.Text=error.Message;}
            finally{busy=false;savePlayer.Enabled=true;}
        };
        load.Click+=async(s,e)=>await RefreshData(); previous.Click+=async(s,e)=>{if(!busy){offset=Math.Max(0,offset-100);await RefreshData();}};next.Click+=async(s,e)=>{if(!busy){offset+=100;await RefreshData();}};
        kind.SelectedIndexChanged+=async(s,e)=>{if(busy)return;offset=0;iconGeneration++;list.Items.Clear();inventoryIcons.Images.Clear();SetupColumns();await RefreshData();};
        list.ItemCheck+=(s,e)=>{
            if(populatingTraits||kind.SelectedIndex!=2)return;
            bool desired=e.NewValue==CheckState.Checked;
            e.NewValue=e.CurrentValue;
            if(busy||traitCheckPending||e.Index<0||e.Index>=list.Items.Count||desired==(e.CurrentValue==CheckState.Checked))return;
            string trait=Convert.ToString(list.Items[e.Index].Tag);
            if(String.IsNullOrEmpty(trait))return;
            traitCheckPending=true;
            BeginInvoke(new Action(async()=>{
                try{if(!IsDisposed)await Change("trait",trait,desired?"true":"false");}
                finally{traitCheckPending=false;}
            }));
        };
        list.SelectedIndexChanged+=(s,e)=>{if(list.SelectedItems.Count==0)return;var row=list.SelectedItems[0];if(kind.SelectedIndex==0&&row.SubItems.Count>2)value.Text=row.SubItems[2].Text;if(kind.SelectedIndex==1&&row.SubItems.Count>2)value.Text=row.SubItems[2].Text;};
        apply.Click+=async(s,e)=>{if(list.SelectedItems.Count==0||busy||kind.SelectedIndex==2)return;string key=kind.SelectedIndex==0?Convert.ToString(list.SelectedItems[0].Tag):list.SelectedItems[0].Text;string action=new[]{"condition","level","trait","healPart"}[kind.SelectedIndex];if(action=="healPart"&&key=="total")return;await Change(action,key,value.Text.Trim());};
        remove.Click+=async(s,e)=>{if(kind.SelectedIndex==0&&list.SelectedItems.Count>0&&MessageBox.Show("Ausgewähltes Item entfernen?",Text,MessageBoxButtons.YesNo)==DialogResult.Yes)await Change("remove",Convert.ToString(list.SelectedItems[0].Tag),"");};
                add.Click+=async(s,e)=>{
            if(busy||kind.SelectedIndex!=0)return;
            using(var picker=new CatalogPickerForm(editor)){
                if(picker.ShowDialog(this)==DialogResult.OK && !String.IsNullOrEmpty(picker.SelectedItemId))
                    await Change("add",picker.SelectedItemId,"");
            }
        };
        bulk.Click+=async(s,e)=>{
            if(busy)return;
            if(kind.SelectedIndex==1&&MessageBox.Show("Alle Fähigkeiten einschließlich modifizierter Skills auf Level 10 setzen?",Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                await Change("maxSkills","","");
            else if(kind.SelectedIndex==2){
                bool positiveOnly=removeNegatives.Checked;
                string confirmation=positiveOnly?"Alle positiven Traits aktivieren und negative Traits entfernen? Neutrale Traits bleiben unverändert.":"Alle Traits aktivieren? Auch negative und sich gegenseitig ausschließende Eigenschaften werden aktiviert.";
                if(MessageBox.Show(confirmation,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes)
                    await Change(positiveOnly?"allTraitsPositive":"allTraits","","true");
            }
        };
        heal.Click+=async(s,e)=>{if(kind.SelectedIndex==3&&MessageBox.Show("Spieler vollständig heilen?",Text,MessageBoxButtons.YesNo)==DialogResult.Yes)await Change("heal","","");};
        SetupColumns();Shown+=async(s,e)=>await RefreshData();FormClosed+=(s,e)=>{iconGeneration++;inventoryIcons.Dispose();};
    }
    void SetupColumns(){
        list.Columns.Clear();list.SmallImageList=kind.SelectedIndex==0?inventoryIcons:null;populatingTraits=true;try{list.CheckBoxes=kind.SelectedIndex==2;}finally{populatingTraits=false;}string[][] cols={new[]{"Item","Typ","Zustand","Maximum","Ausgerüstet","ID"},new[]{"ID","Skill","Level","XP"},new[]{"Trait","Trait-Kosten","ID"},new[]{"ID","Körperteil","Gesundheit","Blutung / Infektion (gesamt)","Biss","Kratzer","Wundinfektion"}};
        foreach(string c in cols[kind.SelectedIndex])list.Columns.Add(c,c=="ID"?110:c=="Typ"?190:c=="Item"||c=="Trait"||c=="Skill"||c=="Körperteil"?180:105);
        value.Enabled=kind.SelectedIndex!=3;value.Visible=valueLabel.Visible=apply.Visible=kind.SelectedIndex!=2;remove.Visible=add.Visible=kind.SelectedIndex==0;heal.Visible=kind.SelectedIndex==3;bulk.Visible=kind.SelectedIndex==1||kind.SelectedIndex==2;removeNegatives.Visible=kind.SelectedIndex==2;bulk.Text=kind.SelectedIndex==1?"Alle Skills auf MAX":"Alle Traits auf true";
        apply.Text=new[]{"Zustand setzen","Level setzen","Trait true/false","Körperteil heilen"}[kind.SelectedIndex];previous.Visible=next.Visible=pageLabel.Visible=kind.SelectedIndex==0;
    }
    string Encode(string data){return data.Length==0?"-":Convert.ToBase64String(Encoding.UTF8.GetBytes(data)).TrimEnd('=').Replace('+','-').Replace('/','_');}
    async Task<string[]> Send(string action,string key,string v){
        foreach(var part in new[]{player,action,key,v})if(part.Contains("\n")||part.Contains("\r"))throw new Exception("Ungültige Eingabe.");
        string result=await bridge("zle1 "+action+" "+Encode(player)+" "+Encode(key)+" "+Encode(v));
        await Task.Delay(1050);
        if(!result.StartsWith("ZLE1 "))throw new Exception("Server-Erweiterung antwortet nicht. AMP-Startargument und Server-Log prüfen.");
        string[] fields=result.Split(new[]{' '},3);
        if(fields.Length!=3)throw new Exception("Ungültige Serverantwort.");
        string decoded=Encoding.UTF8.GetString(Convert.FromBase64String(fields[2]));
        if(fields[1]!="OK")throw new Exception(decoded);
        return decoded.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
    }
    async Task RefreshData(){
        if(busy)return;
        busy=true;kind.Enabled=false;
        int ticket=++iconGeneration;
        try{
            message.Text="Lade Spielerdaten …";
            int category=kind.SelectedIndex;
            string action=new[]{"inventory","skills","traits","health"}[category];
            var lines=await Send(action,"",offset.ToString());
            if(IsDisposed||ticket!=iconGeneration)return;
            list.BeginUpdate();list.Items.Clear();inventoryIcons.Images.Clear();SetupColumns();populatingTraits=true;
            var renderItems=new List<Dictionary<string,object>>();
            foreach(var line in lines){
                if(String.IsNullOrWhiteSpace(line))continue;
                string[] cells=line.Split('\t');
                if(category==0&&cells.Length>=6){
                    var row=new ListViewItem(new[]{cells[1],cells[2],cells[3],cells[4],cells[5],cells[0]});row.Tag=cells[0];list.Items.Add(row);
                    renderItems.Add(editor.FindCatalogItem(cells[2],cells[1]));
                }else if(category==2&&cells.Length>=3){var row=new ListViewItem(new[]{cells[1],cells.Length>3?cells[3]:"",cells[0]});row.Tag=cells[0];row.Checked=String.Equals(cells[2],"true",StringComparison.OrdinalIgnoreCase);list.Items.Add(row);}else if(category!=0&&category!=2)list.Items.Add(new ListViewItem(cells));
            }
            populatingTraits=false;list.EndUpdate();
            pageLabel.Text="Seite "+(offset/100+1);next.Enabled=lines.Length>=100;previous.Enabled=offset>0;
            message.Text=list.Items.Count+" Einträge geladen.";
            if(category==0){
                for(int i=0;i<renderItems.Count;i++){
                    if(IsDisposed||ticket!=iconGeneration)return;
                    using(var image=await editor.CatalogIcon(renderItems[i])){
                        if(IsDisposed||ticket!=iconGeneration)return;
                        if(image!=null){inventoryIcons.Images.Add(image);list.Items[i].ImageIndex=inventoryIcons.Images.Count-1;}
                    }
                }
            }
        }catch(Exception e){if(!IsDisposed)message.Text=e.Message;}
        finally{populatingTraits=false;if(!IsDisposed)kind.Enabled=true;busy=false;}
    }
    async Task Change(string action,string key,string v){if(busy)return;busy=true;kind.Enabled=false;try{message.Text="Änderung wird übertragen …";await Send(action,key,v);message.Text="Änderung bestätigt. Aktualisiere …";await Task.Delay(1100);}catch(Exception e){message.Text=e.Message;kind.Enabled=true;busy=false;return;}kind.Enabled=true;busy=false;await RefreshData();}
}


internal sealed class SavedPlayersForm : Form {
    readonly Func<string,Task<string>> bridge;
    readonly EditorForm editor;
    readonly ListView list=new ListView();
    readonly Label message=new Label(),page=new Label();
    readonly Button prev=new Button(),next=new Button(),open=new Button(),reload=new Button();
    int offset;bool busy;
    public SavedPlayersForm(EditorForm parent,Func<string,Task<string>> command){
        Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);editor=parent;bridge=command;Text="Gespeicherte Charaktere der laufenden Welt";Size=new Size(850,570);MinimumSize=new Size(650,420);StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(21,27,23);ForeColor=Color.WhiteSmoke;
        var top=new FlowLayoutPanel(){Dock=DockStyle.Top,Height=47,Padding=new Padding(8)};
        reload.Text="Aktualisieren";reload.Width=125;prev.Text="‹";prev.Width=45;next.Text="›";next.Width=45;page.AutoSize=true;page.Margin=new Padding(8,7,0,0);
        top.Controls.Add(reload);top.Controls.Add(prev);top.Controls.Add(next);top.Controls.Add(page);
        list.Dock=DockStyle.Fill;list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.BackColor=Color.FromArgb(28,36,30);list.ForeColor=Color.WhiteSmoke;list.HideSelection=false;
        foreach(var c in new[]{"ID","Benutzername","Charakter","Slot","Status"})list.Columns.Add(c,c=="ID"||c=="Slot"?65:c=="Status"?115:250);
        var bottom=new FlowLayoutPanel(){Dock=DockStyle.Bottom,Height=75,Padding=new Padding(8)};open.Text="Offline bearbeiten";open.Width=156;bottom.Controls.Add(open);message.AutoSize=true;message.MaximumSize=new Size(600,0);message.Text="Online-Spieler über die normale Spielerliste bearbeiten.";bottom.Controls.Add(message);
        Controls.Add(list);Controls.Add(bottom);Controls.Add(top);
        reload.Click+=async(s,e)=>await LoadSaved();prev.Click+=async(s,e)=>{if(!busy){offset=Math.Max(0,offset-100);await LoadSaved();}};next.Click+=async(s,e)=>{if(!busy){offset+=100;await LoadSaved();}};
        open.Click+=(s,e)=>OpenSelected();list.DoubleClick+=(s,e)=>OpenSelected();
        list.SelectedIndexChanged+=(s,e)=>open.Enabled=list.SelectedItems.Count>0&&list.SelectedItems[0].SubItems[4].Text=="Offline";
        Shown+=async(s,e)=>await LoadSaved();open.Enabled=false;
    }
    void OpenSelected(){
        if(busy||list.SelectedItems.Count==0)return;
        var selected=list.SelectedItems[0];if(selected.SubItems[4].Text!="Offline"){message.Text="Nur lebende Offline-Charaktere können hier bearbeitet werden.";return;}
        using(var dialog=new LivePlayerForm(editor,"@"+selected.Text,bridge,selected.SubItems[1].Text+" / "+selected.SubItems[2].Text))dialog.ShowDialog(this);
    }
    async Task LoadSaved(){
        if(busy)return;busy=true;reload.Enabled=false;open.Enabled=false;message.Text="Charakterliste wird gelesen …";
        try{
            string encoded=Convert.ToBase64String(Encoding.UTF8.GetBytes(offset.ToString())).TrimEnd('=').Replace('+','-').Replace('/','_');
            string result=await bridge("zle1 roster c2VydmVy - "+encoded);
            if(!result.StartsWith("ZLE1 "))throw new Exception("Server-Erweiterung v0.7 oder neuer antwortet nicht.");
            string[] reply=result.Split(new[]{' '},3);if(reply.Length!=3)throw new Exception("Ungültige Serverantwort.");
            string decoded=Encoding.UTF8.GetString(Convert.FromBase64String(reply[2]));if(reply[1]!="OK")throw new Exception(decoded);
            list.Items.Clear();
            foreach(string line in decoded.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
                string[] cells=line.Split('\t');if(cells.Length==5)list.Items.Add(new ListViewItem(cells));
            }
            page.Text="Seite "+(offset/100+1);next.Enabled=list.Items.Count==100;prev.Enabled=offset>0;message.Text=list.Items.Count+" gespeicherte Charaktere. Wähle einen Offline-Charakter.";
        }catch(Exception e){message.Text=e.Message;}
        await Task.Delay(1050);busy=false;reload.Enabled=true;
    }
}




internal sealed class CatalogPickerForm : Form {
    readonly EditorForm owner;
    readonly ListView list=new ListView();
    readonly ImageList images=new ImageList(){ImageSize=new Size(40,40),ColorDepth=ColorDepth.Depth32Bit};
    readonly TextBox search=new TextBox(),itemId=new TextBox();
    readonly ComboBox mods=new ComboBox();
    readonly Label count=new Label();
    readonly Button prev=new Button(),next=new Button(),add=new Button();
    int page,generation;
    public string SelectedItemId{get;private set;}
    public CatalogPickerForm(EditorForm editor){
        owner=editor;Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        Text="Item aus Katalog hinzufügen";Size=new Size(880,650);MinimumSize=new Size(680,480);StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(21,27,23);ForeColor=Color.WhiteSmoke;
        var top=new FlowLayoutPanel(){Dock=DockStyle.Top,Height=48,Padding=new Padding(8),WrapContents=false};
        top.Controls.Add(new Label(){Text="Suche",AutoSize=true,Margin=new Padding(3,8,3,3)});
        search.Width=260;top.Controls.Add(search);
        mods.Width=220;mods.DropDownStyle=ComboBoxStyle.DropDownList;mods.Items.Add("Grundspiel");mods.Items.Add("Alle Mods");
        foreach(string name in owner.CatalogItems().Select(i=>EditorForm.V(i,"mod")).Distinct().Where(x=>x!="Grundspiel").OrderBy(x=>x))mods.Items.Add(name);
        mods.SelectedIndex=0;top.Controls.Add(mods);
        list.Dock=DockStyle.Fill;list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.HideSelection=false;list.BackColor=Color.FromArgb(28,36,30);list.ForeColor=Color.WhiteSmoke;list.SmallImageList=images;
        list.Columns.Add("Item",250);list.Columns.Add("Mod",170);list.Columns.Add("Kategorie",130);list.Columns.Add("Item-ID",230);
        var bottom=new FlowLayoutPanel(){Dock=DockStyle.Bottom,Height=88,Padding=new Padding(8),WrapContents=true};
        prev.Text="Zurück";prev.Width=90;next.Text="Weiter";next.Width=90;count.AutoSize=true;count.Margin=new Padding(8,7,0,0);
        bottom.Controls.Add(prev);bottom.Controls.Add(next);bottom.Controls.Add(count);bottom.SetFlowBreak(count,true);
        bottom.Controls.Add(new Label(){Text="Ausgewählte Item-ID",AutoSize=true,Margin=new Padding(3,8,3,3)});itemId.Width=260;bottom.Controls.Add(itemId);
        add.Text="Item hinzufügen";add.Width=150;add.Height=28;bottom.Controls.Add(add);
        var cancel=new Button(){Text="Abbrechen",Width=110,Height=28,DialogResult=DialogResult.Cancel};bottom.Controls.Add(cancel);
        Controls.Add(list);Controls.Add(bottom);Controls.Add(top);
        AcceptButton=add;CancelButton=cancel;
        search.TextChanged+=(s,e)=>{page=0;Render();};
        mods.SelectedIndexChanged+=(s,e)=>{page=0;Render();};
        prev.Click+=(s,e)=>{page--;Render();};next.Click+=(s,e)=>{page++;Render();};
        list.SelectedIndexChanged+=(s,e)=>{if(list.SelectedItems.Count>0)itemId.Text=Convert.ToString(list.SelectedItems[0].Tag);};
        list.DoubleClick+=(s,e)=>SelectItem();add.Click+=(s,e)=>SelectItem();
        itemId.TextChanged+=(s,e)=>add.Enabled=!String.IsNullOrWhiteSpace(itemId.Text);
        add.Enabled=false;
        Shown+=(s,e)=>{Render();search.Focus();};
        FormClosed+=(s,e)=>{generation++;images.Dispose();};
    }
    void SelectItem(){
        string value=itemId.Text.Trim();
        if(!Regex.IsMatch(value,@"^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$")){MessageBox.Show("Bitte eine gültige Item-ID auswählen.",Text);return;}
        SelectedItemId=value;DialogResult=DialogResult.OK;Close();
    }
    async void Render(){
        int ticket=++generation;
        string query=search.Text.Trim().ToLowerInvariant(),mod=mods.SelectedItem==null?"Grundspiel":mods.SelectedItem.ToString();
        var filtered=owner.CatalogItems().Where(i=>(mod=="Alle Mods"||EditorForm.V(i,"mod")==mod)&&(query.Length==0||(EditorForm.V(i,"name")+" "+EditorForm.V(i,"id")+" "+EditorForm.V(i,"category")+" "+EditorForm.V(i,"mod")).ToLowerInvariant().Contains(query))).ToList();
        const int pageSize=48;
        int max=Math.Max(0,(filtered.Count-1)/pageSize);page=Math.Max(0,Math.Min(page,max));
        var entries=filtered.Skip(page*pageSize).Take(pageSize).ToList();
        count.Text=filtered.Count+" Items | Seite "+(page+1)+"/"+(max+1);
        if(owner.CatalogItems().Count==0)count.Text="Katalog noch nicht geladen. Item-ID kann manuell eingegeben werden.";
        prev.Enabled=page>0;next.Enabled=page<max;
        list.BeginUpdate();list.Items.Clear();images.Images.Clear();itemId.Clear();
        foreach(var entry in entries){
            var row=new ListViewItem(EditorForm.V(entry,"name"));row.Tag=EditorForm.V(entry,"id");
            row.SubItems.Add(EditorForm.V(entry,"mod"));row.SubItems.Add(EditorForm.V(entry,"category"));row.SubItems.Add(EditorForm.V(entry,"id"));list.Items.Add(row);
        }
        list.EndUpdate();
        for(int i=0;i<entries.Count;i++){
            if(IsDisposed||ticket!=generation)return;
            using(var image=await owner.CatalogIcon(entries[i])){
                if(IsDisposed||ticket!=generation)return;
                if(image!=null){images.Images.Add(image);list.Items[i].ImageIndex=images.Images.Count-1;}
            }
        }
    }
}







