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
    
    readonly JavaScriptSerializer json=new JavaScriptSerializer(){MaxJsonLength=Int32.MaxValue};
    readonly EditorUpdates updates=new EditorUpdates();
    readonly Dictionary<string,TextBox> fields=new Dictionary<string,TextBox>();
    readonly Dictionary<int,Bitmap> pages=new Dictionary<int,Bitmap>();
    readonly LinkedList<int> pageLru=new LinkedList<int>();
    readonly System.Windows.Forms.Timer catalogSearchTimer=new System.Windows.Forms.Timer(){Interval=220},vehicleSearchTimer=new System.Windows.Forms.Timer(){Interval=220},gameUpdateTimer=new System.Windows.Forms.Timer(){Interval=600000};
    readonly Label localGameStatus=new Label();
    string lastGameBuild="";bool gameChecking;int catalogRevision;
    Dictionary<string,List<Dictionary<string,object>>> itemIndex=new Dictionary<string,List<Dictionary<string,object>>>(StringComparer.OrdinalIgnoreCase);
    readonly ListView catalog=new ListView();
    readonly FlowLayoutPanel catalogGrid=new FlowLayoutPanel(){Dock=DockStyle.Fill,AutoScroll=true,WrapContents=true,Tag="background",Padding=new Padding(4)};
    CatalogTile selectedTile;
    readonly ImageList icons=new ImageList(){ImageSize=new Size(40,40),ColorDepth=ColorDepth.Depth32Bit};
    readonly ComboBox mods=new ComboBox(),categories=new ComboBox();
    readonly FlowLayoutPanel toolPlayers=new FlowLayoutPanel(){Dock=DockStyle.Fill,AutoScroll=true,WrapContents=true,Tag="surface"};
    readonly FlowLayoutPanel teleportPlayers=new FlowLayoutPanel(){Width=245,Height=132,AutoScroll=true,WrapContents=true,Tag="surface"};
    readonly ListBox skillList=new ListBox(){Dock=DockStyle.Fill,BorderStyle=BorderStyle.None};
    readonly ComboBox regionSelect=new ComboBox(){Width=240,DropDownStyle=ComboBoxStyle.DropDownList};
    readonly Label toolSelection=new Label(),regionCoordinates=new Label(),vehicleCount=new Label();
    readonly ListView vehicleList=new ListView(){Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false};
    readonly ImageList vehicleIcons=new ImageList(){ImageSize=new Size(96,64),ColorDepth=ColorDepth.Depth32Bit};
    readonly TextBox vehicleSearch=new TextBox(){Width=210};
    readonly Button vehiclePrev=new Button(),vehicleNext=new Button();
    List<Dictionary<string,object>> skillData=new List<Dictionary<string,object>>(),localVehicleData=new List<Dictionary<string,object>>(),serverVehicleRows=new List<Dictionary<string,object>>(),vehicleData=new List<Dictionary<string,object>>(),regionData=new List<Dictionary<string,object>>();
    int vehiclePage,vehicleGeneration,connectionGeneration;
    bool vehicleLoading,vehicleVerified,serverConnected;
    Button vehicleSpawn,vehicleRefresh;
    readonly ListBox players=new ListBox();
    readonly TextBox log=new TextBox();
    readonly Label status=new Label(), count=new Label(),pageTitle=new Label(),pageDescription=new Label(),playerMetric=new Label(),catalogMetric=new Label(),modMetric=new Label(),selectedPreview=new Label();
    readonly Dictionary<string,Panel> screens=new Dictionary<string,Panel>();
    readonly Dictionary<string,Button> navigation=new Dictionary<string,Button>();
    readonly Dictionary<string,string> descriptions=new Dictionary<string,string>();
    readonly Panel screenHost=new Panel();
    readonly PictureBox itemPreview=new PictureBox();
    string activePage="Übersicht";int previewGeneration;
    readonly Button prev=new Button(), next=new Button();
    List<Dictionary<string,object>> items=new List<Dictionary<string,object>>();
    int currentPage=0, generation=0;
    string url, token, runtime;
    Process child;
    bool working, scanning, updating, updateInstalling, closing;
    public EditorForm(){
        Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        Text="Zomboid Live Editor • v"+EditorUpdates.DesktopVersion;Width=1400;Height=880;MinimumSize=new Size(1100,720);StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi;Font=new Font("Segoe UI",10);SuspendLayout();
        var shell=new TableLayoutPanel(){Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0),Tag="background"};
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,236));shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var sidebar=new TableLayoutPanel(){Dock=DockStyle.Fill,RowCount=3,ColumnCount=1,Margin=new Padding(0),Padding=new Padding(18,16,18,16),Tag="sidebar"};
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute,104));sidebar.RowStyles.Add(new RowStyle(SizeType.Percent,100));sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute,72));
        var brand=new FlowLayoutPanel(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=new Padding(0),Tag="sidebar"};
        brand.Controls.Add(new PictureBox(){Image=Icon.ToBitmap(),Width=36,Height=36,SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(2,0,0,6)});
        brand.Controls.Add(new Label(){Text="Zomboid Live Editor",AutoSize=true,Tag="section",Margin=new Padding(2,0,0,0)});
        brand.Controls.Add(new Label(){Text="Build 42 · Serververwaltung",AutoSize=true,Tag="muted",Margin=new Padding(2,3,0,0)});
        sidebar.Controls.Add(brand,0,0);
        var nav=new FlowLayoutPanel(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=new Padding(0),Tag="sidebar"};
        foreach(string name in new[]{"Übersicht","Item-Katalog","Spieler","Werkzeuge","Konsole","Einstellungen"}){
            var b=new Button(){Text="  "+name,Width=194,Height=44,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0,3,0,3),Tag="nav"};
            b.Click+=(sender,e)=>ShowScreen(name);navigation[name]=b;nav.Controls.Add(b);
        }
        sidebar.Controls.Add(nav,0,1);
        var footer=new FlowLayoutPanel(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Tag="sidebar",Margin=new Padding(0)};
        footer.Controls.Add(new Label(){Text="VERSION "+EditorUpdates.DesktopVersion,AutoSize=true,Tag="muted",Margin=new Padding(2,6,0,1)});

        sidebar.Controls.Add(footer,0,2);shell.Controls.Add(sidebar,0,0);
        var main=new TableLayoutPanel(){Dock=DockStyle.Fill,RowCount=2,ColumnCount=1,Margin=new Padding(0),Padding=new Padding(22,16,22,18),Tag="background"};
        main.RowStyles.Add(new RowStyle(SizeType.Absolute,84));main.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var mast=new TableLayoutPanel(){Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Tag="background",Margin=new Padding(0,0,0,10)};
        mast.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));mast.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,220));
        var titles=new FlowLayoutPanel(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Tag="background",Margin=new Padding(0),Padding=new Padding(0)};
        pageTitle.AutoSize=true;pageTitle.Tag="title";pageTitle.Margin=new Padding(0);pageDescription.AutoSize=true;pageDescription.Tag="muted";pageDescription.Margin=new Padding(1,3,0,0);titles.Controls.Add(pageTitle);titles.Controls.Add(pageDescription);mast.Controls.Add(titles,0,0);
        status.Text=Localization.T("Startet …");status.Tag="accent";status.TextAlign=ContentAlignment.MiddleRight;status.Dock=DockStyle.Fill;mast.Controls.Add(status,1,0);main.Controls.Add(mast,0,0);
        screenHost.Dock=DockStyle.Fill;screenHost.Tag="background";screenHost.Margin=new Padding(0);main.Controls.Add(screenHost,0,1);shell.Controls.Add(main,1,0);Controls.Add(shell);
        CreateOverview();CreatePlayers();CreateCatalog();CreateTools();CreateConsole();CreateSettings();
        foreach(string key in new[]{"host","port","password"})fields[key].TextChanged+=(s,e)=>{connectionGeneration++;serverConnected=false;vehicleVerified=false;serverVehicleRows.Clear();vehicleData.Clear();players.Items.Clear();fields["player"].Clear();playerMetric.Text="0";RefreshToolPlayers();RenderVehicles();status.Text=Localization.T("Bereit");};
        string initial=screens.ContainsKey(Appearance.Current.StartPage)?Appearance.Current.StartPage:"Übersicht";
        catalogSearchTimer.Tick+=(sender,e)=>{catalogSearchTimer.Stop();currentPage=0;RenderCatalog();};vehicleSearchTimer.Tick+=(sender,e)=>{vehicleSearchTimer.Stop();vehiclePage=0;RenderVehicles();};gameUpdateTimer.Tick+=async(sender,e)=>await CheckGameFiles(false);ShowScreen(initial);ApplyAppearance();RenderCatalog();
        Shown+=async(s,e)=>await Start();FormClosing+=(s,e)=>{closing=true;catalogSearchTimer.Stop();vehicleSearchTimer.Stop();gameUpdateTimer.Stop();Stop();};ResumeLayout(true);
    }
    Panel NewScreen(string name,string description){
        var screen=new Panel(){Dock=DockStyle.Fill,Tag="background",Visible=false,Margin=new Padding(0)};
        screens[name]=screen;descriptions[name]=description;screenHost.Controls.Add(screen);return screen;
    }
    void ShowScreen(string name){
        if(!screens.ContainsKey(name))return;
        activePage=name;foreach(var entry in screens)entry.Value.Visible=entry.Key==name;
        screens[name].BringToFront();pageTitle.Text=Localization.T(name);pageDescription.Text=Localization.T(descriptions[name]);if(name=="Item-Katalog"&&fields.ContainsKey("search"))RenderCatalog();if(name=="Werkzeuge"&&fields.ContainsKey("perk")){RefreshToolPlayers();RenderVehicles();if(serverConnected&&!vehicleVerified&&!vehicleLoading){var load=LoadServerVehicles();}}
        foreach(var entry in navigation){entry.Value.Tag=entry.Key==name?"nav-active":"nav";Appearance.Apply(entry.Value);}
    }
    TableLayoutPanel Grid(int cols,int rows,string role="background"){
        return new TableLayoutPanel(){Dock=DockStyle.Fill,ColumnCount=cols,RowCount=rows,Margin=new Padding(0),Tag=role};
    }
    Panel Card(){return new Panel(){Dock=DockStyle.Fill,Padding=new Padding(18),Margin=new Padding(0,0,12,12),Tag="card"};}
    FlowLayoutPanel Stack(Control owner){var flow=new FlowLayoutPanel(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Margin=new Padding(0),Tag="surface"};owner.Controls.Add(flow);return flow;}
    FlowLayoutPanel Row(){return new FlowLayoutPanel(){Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0),Tag="surface"};}
    Label LabelFor(string text,string role="muted"){return new Label(){Text=text,Tag=role,AutoSize=true,Margin=new Padding(2,3,2,6)};}
    void Heading(Control p,string text){p.Controls.Add(LabelFor(text,"section"));}
    void Note(Control parent,string text,int width){var note=LabelFor(text);note.MaximumSize=new Size(width,0);parent.Controls.Add(note);}
    TextBox Field(Control p,string name,string label,string value,int width){p.Controls.Add(LabelFor(label));return FieldInline(p,name,value,width);}
    TextBox FieldInline(Control p,string name,string value,int width){var t=new TextBox(){Text=value,Width=width,BorderStyle=BorderStyle.FixedSingle,Margin=new Padding(2,2,2,8)};fields[name]=t;p.Controls.Add(t);return t;}
    void StyleButton(Button b,string text,int width,bool primary=false){b.Text=text;b.Width=width;b.Height=36;b.Tag=primary?"primary":"secondary";b.Margin=new Padding(2,3,5,5);b.FlatStyle=FlatStyle.Flat;}
    Button Action(Control p,string text,Func<Task> run,int width,bool primary=false){
        var b=new Button();StyleButton(b,text,width,primary);
        b.Click+=async(s,e)=>{b.Enabled=false;try{await run();}catch(Exception ex){Write(ex.Message);MessageBox.Show(ex.Message,Text);}finally{if(!b.IsDisposed)b.Enabled=true;}};
        p.Controls.Add(b);return b;
    }
    void CreateOverview(){
        var screen=NewScreen("Übersicht","Verbindung, Spielstand und Aktualisierungen");
        var layout=Grid(1,2);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,118));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));screen.Controls.Add(layout);
        var metrics=Grid(3,1);for(int i=0;i<3;i++)metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,33.33f));layout.Controls.Add(metrics,0,0);
        Metric(metrics,0,"Online-Spieler",playerMetric);Metric(metrics,1,"Grundspiel-Items",catalogMetric);Metric(metrics,2,"Erkannte Mods",modMetric);
        var content=Grid(2,1);content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,53));content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,47));layout.Controls.Add(content,0,1);
        var conn=Card();content.Controls.Add(conn,0,0);var f=Stack(conn);Heading(f,"Serververbindung");
        Note(f,"Verwalte deinen Project-Zomboid-Dedicated-Server über RCON.",355);
        Field(f,"host","Server-IP / Host","127.0.0.1",340);Field(f,"port","RCON-Port","27015",340);Field(f,"password","RCON-Passwort","",340).UseSystemPasswordChar=true;
        Action(f,"Verbinden & Spieler laden",async()=>await Run("players"),340,true);
        Action(f,"Verbindung speichern",async()=>await Profile("POST"),340);
        Action(f,"Gespeicherte Daten löschen",async()=>{if(Confirm("Gespeicherte Verbindungsdaten löschen?"))await Profile("DELETE");},340);
        var maintenance=Card();content.Controls.Add(maintenance,1,0);var m=Stack(maintenance);Heading(m,"Server & Wartung");
        Note(m,"Spielstand sichern und installierte Server-Erweiterung verwalten.",340);
        Action(m,"Spielstand speichern",async()=>{if(Confirm("Spielstand speichern?"))await Run("save");},320,true);
        Action(m,"Server-JAR installieren",async()=>{using(var dialog=new ServerInstallForm(updates,fields["host"].Text.Trim(),BridgeCommand,fields["port"].Text.Trim()))dialog.ShowDialog(this);await Task.FromResult(0);},320);
        Action(m,"Updates überprüfen",CheckAndInstallUpdate,320);
        Action(m,"Spieler verwalten",async()=>{ShowScreen("Spieler");await Task.FromResult(0);},320);
        Action(m,"Item-Katalog öffnen",async()=>{ShowScreen("Item-Katalog");await Task.FromResult(0);},320);
        Note(m,"Design und Darstellung kannst du unter Einstellungen ändern.",340);
    }
    void Metric(TableLayoutPanel parent,int col,string label,Label metric){
        var card=Card();card.Padding=new Padding(15,9,15,8);parent.Controls.Add(card,col,0);var f=Stack(card);f.AutoScroll=false;
        f.Controls.Add(LabelFor(label));metric.Text="—";metric.Tag="metric";metric.AutoSize=true;metric.Margin=new Padding(1,0,0,0);f.Controls.Add(metric);
    }
    void CreatePlayers(){
        var screen=NewScreen("Spieler","Online-Charaktere und gespeicherte Spieler bearbeiten");
        var grid=Grid(2,1);grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));screen.Controls.Add(grid);
        var live=Card();grid.Controls.Add(live,0,0);
        var table=Grid(1,3,"surface");table.RowStyles.Add(new RowStyle(SizeType.Absolute,60));table.RowStyles.Add(new RowStyle(SizeType.Percent,100));table.RowStyles.Add(new RowStyle(SizeType.Absolute,60));live.Controls.Add(table);
        var head=Row();head.Controls.Add(LabelFor("Online-Spieler","heading"));Action(head,"Aktualisieren",async()=>await Run("players"),130);table.Controls.Add(head,0,0);
        players.Dock=DockStyle.Fill;players.BorderStyle=BorderStyle.None;players.SelectedIndexChanged+=(s,e)=>{if(players.SelectedItem!=null)fields["player"].Text=players.SelectedItem.ToString();};table.Controls.Add(players,0,1);
        var foot=Row();Action(foot,"Spieler live bearbeiten",OpenLive,220,true);table.Controls.Add(foot,0,2);players.DoubleClick+=async(s,e)=>await OpenLive();
        var saved=Card();grid.Controls.Add(saved,1,0);var controls=Stack(saved);Heading(controls,"Ausgewählter Charakter");Field(controls,"player","Benutzername","",300);
        Action(controls,"Inventar, Skills, Traits & Gesundheit",OpenLive,300,true);
        Heading(controls,"Offline-Charaktere");Note(controls,"Gespeicherte Spieler unabhängig vom Online-Status durchsuchen und bearbeiten.",300);
        Action(controls,"Gespeicherte Charaktere",async()=>{using(var dialog=new SavedPlayersForm(this,BridgeCommand))dialog.ShowDialog(this);await Task.FromResult(0);},300);
    }
    async Task OpenLive(){
        if(String.IsNullOrWhiteSpace(fields["player"].Text)){MessageBox.Show(Localization.T("Bitte einen Spieler auswählen."),Text);return;}
        using(var dialog=new LivePlayerForm(this,fields["player"].Text.Trim(),BridgeCommand))dialog.ShowDialog(this);
        await Task.FromResult(0);
    }
    TextBox MirrorPlayer(Control parent,int width){
        parent.Controls.Add(LabelFor("Spieler"));
        var t=new TextBox(){Width=width,Text=fields["player"].Text,Margin=new Padding(2,2,2,8)};
        t.TextChanged+=(s,e)=>{if(fields["player"].Text!=t.Text)fields["player"].Text=t.Text;};
        fields["player"].TextChanged+=(s,e)=>{if(t.Text!=fields["player"].Text)t.Text=fields["player"].Text;};parent.Controls.Add(t);return t;
    }
    void CreateCatalog(){
        var screen=NewScreen("Item-Katalog","Gegenstände aus dem Grundspiel und deinen Mods durchsuchen");
        var grid=Grid(2,1);grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,315));screen.Controls.Add(grid);
        var browsing=Card();grid.Controls.Add(browsing,0,0);var content=Grid(1,4,"surface");
        content.RowStyles.Add(new RowStyle(SizeType.Absolute,58));content.RowStyles.Add(new RowStyle(SizeType.Absolute,58));content.RowStyles.Add(new RowStyle(SizeType.Percent,100));content.RowStyles.Add(new RowStyle(SizeType.Absolute,58));browsing.Controls.Add(content);
                var searchRow=Row();var searchLabel=LabelFor("Suche");searchRow.Controls.Add(searchLabel);var searchInput=FieldInline(searchRow,"search","",270);searchInput.TextChanged+=(s,e)=>{catalogSearchTimer.Stop();catalogSearchTimer.Start();};var reloadCatalog=Action(searchRow,"Neu laden",LoadCatalog,110);
        searchRow.Layout+=(sender,e)=>{
            int fit=Math.Max(100,Math.Min(270,searchRow.ClientSize.Width-searchLabel.Width-reloadCatalog.Width-34));
            if(searchInput.Width!=fit)searchInput.Width=fit;
        };
        content.Controls.Add(searchRow,0,0);
        var filters=Row();mods.Width=174;mods.DropDownStyle=ComboBoxStyle.DropDownList;mods.Items.AddRange(new object[]{"Grundspiel","Alle Mods"});mods.SelectedIndex=0;
        categories.Width=166;categories.DropDownStyle=ComboBoxStyle.DropDownList;categories.Items.Add("Alle Kategorien");categories.SelectedIndex=0;
        mods.SelectedIndexChanged+=(s,e)=>{currentPage=0;RenderCatalog();};categories.SelectedIndexChanged+=(s,e)=>{currentPage=0;RenderCatalog();};
                filters.Controls.Add(mods);filters.Controls.Add(categories);var viewToggle=Action(filters,"Liste / Raster",async()=>{Appearance.Current.Grid=!Appearance.Current.Grid;SaveAppearance();ApplyAppearance();RenderCatalog();await Task.FromResult(0);},130);
        filters.Layout+=(sender,e)=>{
            int fit=Math.Max(92,Math.Min(174,(filters.ClientSize.Width-viewToggle.Width-32)/2));
            if(mods.Width!=fit)mods.Width=fit;
            if(categories.Width!=fit)categories.Width=fit;
        };
        content.Controls.Add(filters,0,1);
        catalog.Dock=DockStyle.Fill;catalog.View=View.Details;catalog.FullRowSelect=true;catalog.HideSelection=false;catalog.MultiSelect=false;catalog.BorderStyle=BorderStyle.None;catalog.SmallImageList=icons;catalog.LargeImageList=icons;
        catalog.Columns.Add("Item",260);catalog.Columns.Add("Mod",170);catalog.Columns.Add("Kategorie",145);catalog.Columns.Add("Item-ID",260);catalog.SelectedIndexChanged+=async(s,e)=>await PreviewSelection();catalog.Resize+=(s,e)=>ResizeCatalogColumns();
        var catalogHost=new Panel(){Dock=DockStyle.Fill,Tag="background",Margin=new Padding(0)};catalogHost.Controls.Add(catalog);catalogHost.Controls.Add(catalogGrid);content.Controls.Add(catalogHost,0,2);
        var paging=Row();StyleButton(prev,"Zurück",90);StyleButton(next,"Weiter",90);prev.Click+=(s,e)=>{currentPage--;RenderCatalog();};next.Click+=(s,e)=>{currentPage++;RenderCatalog();};paging.Controls.Add(prev);paging.Controls.Add(next);count.AutoSize=true;count.Tag="muted";count.Margin=new Padding(8,10,0,0);paging.Controls.Add(count);content.Controls.Add(paging,0,3);
        var inspector=Card();grid.Controls.Add(inspector,1,0);var a=Stack(inspector);Heading(a,"Gegenstand vergeben");
        itemPreview.Size=new Size(110,110);itemPreview.SizeMode=PictureBoxSizeMode.Zoom;itemPreview.Margin=new Padding(0,6,0,7);a.Controls.Add(itemPreview);
        selectedPreview.Text="Kein Gegenstand ausgewählt";selectedPreview.Tag="section";selectedPreview.AutoSize=true;selectedPreview.MaximumSize=new Size(248,0);a.Controls.Add(selectedPreview);
        MirrorPlayer(a,248);Field(a,"item","Item-ID","",248);Field(a,"count","Anzahl","1",248);Action(a,"Item vergeben",async()=>await Run("items"),248,true);
        Heading(a,"Katalogquelle");Field(a,"version","Build-Version","42.99",248);Field(a,"extra","Zusätzlicher Mod-Ordner","",248);Action(a,"Katalog aktualisieren",LoadCatalog,248);
    }
    void ResizeCatalogColumns(){
        if(catalog.View!=View.Details||catalog.Columns.Count!=4)return;
        int available=Math.Max(0,catalog.ClientSize.Width-3);
        if(available<300)return;
        catalog.Columns[0].Width=(int)(available*.34);catalog.Columns[1].Width=(int)(available*.20);catalog.Columns[2].Width=(int)(available*.18);catalog.Columns[3].Width=available-catalog.Columns[0].Width-catalog.Columns[1].Width-catalog.Columns[2].Width-5;
    }
    async Task PreviewSelection(){
        int ticket=++previewGeneration;
        if(catalog.SelectedItems.Count==0)return;
        var row=catalog.SelectedItems[0];var entry=row.Tag as Dictionary<string,object>;if(entry==null)return;
        await SelectCatalogEntry(entry,ticket);
    }
    async Task SelectCatalogEntry(Dictionary<string,object> entry,int ticket){
        fields["item"].Text=V(entry,"id");selectedPreview.Text=V(entry,"name");
        var image=await CatalogIcon(entry);
        if(ticket!=previewGeneration||IsDisposed){if(image!=null)image.Dispose();return;}
        var old=itemPreview.Image;itemPreview.Image=image;if(old!=null)old.Dispose();
    }
    void CreateTools(){
        var screen=NewScreen("Werkzeuge","XP, Teleportation und Fahrzeuge über RCON");
        var grid=Grid(1,2);grid.RowStyles.Add(new RowStyle(SizeType.Absolute,160));grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));screen.Controls.Add(grid);
        var selected=Card();grid.Controls.Add(selected,0,0);
        var selector=Grid(1,2,"surface");selector.RowStyles.Add(new RowStyle(SizeType.Absolute,50));selector.RowStyles.Add(new RowStyle(SizeType.Percent,100));selected.Controls.Add(selector);
        var header=Row();header.Controls.Add(LabelFor("Spieler auswählen","heading"));Action(header,"Aktualisieren",async()=>await Run("players"),140);
        toolSelection.Text="Kein Spieler ausgewählt";toolSelection.Tag="accent";toolSelection.AutoSize=true;toolSelection.Margin=new Padding(8,12,3,0);header.Controls.Add(toolSelection);selector.Controls.Add(header,0,0);selector.Controls.Add(toolPlayers,0,1);
        fields["player"].TextChanged+=(s,e)=>{RefreshToolPlayers();};
        var cards=Grid(3,1);cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,32));cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,34));cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,34));grid.Controls.Add(cards,0,1);
        fields["perk"]=new TextBox(){Text=""};fields["target"]=new TextBox();fields["vehicle"]=new TextBox();fields["x"]=new TextBox();fields["y"]=new TextBox();fields["z"]=new TextBox();
        var card=Card();cards.Controls.Add(card,0,0);
        var skillPanel=Grid(1,4,"surface");skillPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,48));skillPanel.RowStyles.Add(new RowStyle(SizeType.Percent,100));skillPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,100));skillPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,52));card.Controls.Add(skillPanel);
        var skillHeader=Row();skillHeader.Controls.Add(LabelFor("Fähigkeiten","heading"));skillPanel.Controls.Add(skillHeader,0,0);
        skillList.DisplayMember="Name";skillList.SelectedIndexChanged+=(s,e)=>{var choice=skillList.SelectedItem as ToolChoice;fields["perk"].Text=choice==null?"":choice.Id;};skillPanel.Controls.Add(skillList,0,1);
        var xp=Row();xp.WrapContents=true;xp.Controls.Add(LabelFor("XP"));FieldInline(xp,"amount","100",95);Action(xp,"XP vergeben",async()=>await RunTool("xp"),130,true);skillPanel.Controls.Add(xp,0,2);
        var registry=Row();Action(registry,"Server-Skills laden",LoadServerSkills,190);skillPanel.Controls.Add(registry,0,3);
        card=Card();cards.Controls.Add(card,1,0);var a=Stack(card);Heading(a,"Teleportieren");Heading(a,"Zum Spieler");
        a.Controls.Add(teleportPlayers);
        Heading(a,"Zur Region");regionSelect.DisplayMember="Name";a.Controls.Add(regionSelect);
        regionCoordinates.Tag="muted";regionCoordinates.AutoSize=true;regionCoordinates.Margin=new Padding(3,8,3,7);regionCoordinates.MinimumSize=new Size(0,22);a.Controls.Add(regionCoordinates);
        regionSelect.SelectedIndexChanged+=(s,e)=>{
            var choice=regionSelect.SelectedItem as ToolChoice;
            if(choice==null){fields["x"].Clear();fields["y"].Clear();fields["z"].Clear();regionCoordinates.Text="";return;}
            fields["x"].Text=V(choice.Data,"x");fields["y"].Text=V(choice.Data,"y");fields["z"].Text=V(choice.Data,"z");
            regionCoordinates.Text=fields["x"].Text+", "+fields["y"].Text+", "+fields["z"].Text;
        };
        Action(a,"Zur Region teleportieren",async()=>{if(regionSelect.SelectedItem==null){MessageBox.Show(Localization.T("Bitte eine Region auswählen."),Text);return;}if(Confirm("Spieler teleportieren?"))await RunTool("teleportCoords");},240,true);
        Note(a,"Die Regionen verwenden Spawnpunkte aus den installierten Karten.",240);
        card=Card();cards.Controls.Add(card,2,0);
        var vp=Grid(1,6,"surface");vp.RowStyles.Add(new RowStyle(SizeType.Absolute,43));vp.RowStyles.Add(new RowStyle(SizeType.Absolute,48));vp.RowStyles.Add(new RowStyle(SizeType.Absolute,42));vp.RowStyles.Add(new RowStyle(SizeType.Percent,100));vp.RowStyles.Add(new RowStyle(SizeType.Absolute,52));vp.RowStyles.Add(new RowStyle(SizeType.Absolute,52));card.Controls.Add(vp);
        var vh=Row();vh.Controls.Add(LabelFor("Fahrzeuge","heading"));vp.Controls.Add(vh,0,0);
        var vr=Row();vehicleRefresh=Action(vr,"Server-Fahrzeuge laden",LoadServerVehicles,195);vp.Controls.Add(vr,0,1);
        var sr=Row();vehicleSearch.Dock=DockStyle.Fill;vehicleSearch.Margin=new Padding(0,4,0,4);sr.Controls.Add(vehicleSearch);sr.Layout+=(s,e)=>{int width=Math.Max(90,sr.ClientSize.Width-10);if(vehicleSearch.Width!=width)vehicleSearch.Width=width;};vehicleSearch.TextChanged+=(s,e)=>{vehicleSearchTimer.Stop();vehicleSearchTimer.Start();};vp.Controls.Add(sr,0,2);
        vehicleList.SmallImageList=vehicleIcons;vehicleList.Columns.Add("Fahrzeug",200);vehicleList.SelectedIndexChanged+=(s,e)=>{
            var entry=vehicleList.SelectedItems.Count>0?vehicleList.SelectedItems[0].Tag as Dictionary<string,object>:null;
            fields["vehicle"].Text=entry==null?"":V(entry,"id");
            if(vehicleSpawn!=null)vehicleSpawn.Enabled=vehicleVerified&&!vehicleLoading&&entry!=null;
        };vp.Controls.Add(vehicleList,0,3);
        var paging=Row();StyleButton(vehiclePrev,"‹",42);StyleButton(vehicleNext,"›",42);vehiclePrev.Click+=(s,e)=>{vehiclePage--;RenderVehicles();};vehicleNext.Click+=(s,e)=>{vehiclePage++;RenderVehicles();};paging.Controls.Add(vehiclePrev);paging.Controls.Add(vehicleNext);vehicleCount.AutoSize=true;vehicleCount.Tag="muted";vehicleCount.Margin=new Padding(3,13,0,0);paging.Controls.Add(vehicleCount);vp.Controls.Add(paging,0,4);
        var spawn=Row();vehicleSpawn=Action(spawn,"Fahrzeug spawnen",async()=>{if(Confirm("Fahrzeug erzeugen?"))await RunTool("vehicle");},190,true);vehicleSpawn.Enabled=false;vp.Controls.Add(spawn,0,5);
    }
    sealed class ToolChoice{
        public string Id{get;set;}public string Name{get;set;}public Dictionary<string,object> Data{get;set;}
        public override string ToString(){return Name;}
    }
    async Task RunTool(string action){
        if(!players.Items.Contains(fields["player"].Text)){MessageBox.Show(Localization.T("Bitte einen Spieler auswählen."),Text);return;}
        if(action=="teleport"&&(!players.Items.Contains(fields["target"].Text)||fields["player"].Text==fields["target"].Text))return;
        if(action=="xp"&&String.IsNullOrWhiteSpace(fields["perk"].Text)){MessageBox.Show(Localization.T("Bitte eine Fähigkeit auswählen."),Text);return;}
        if(action=="vehicle"){
            string id=fields["vehicle"].Text;
            if(!vehicleVerified||vehicleLoading||!vehicleData.Any(x=>V(x,"id")==id)){MessageBox.Show(Localization.T("Bitte ein Fahrzeug vom Server auswählen."),Text);return;}
            string result=await BridgeCommand("zle1 spawnVehicle "+EncodeBridge(fields["player"].Text)+" "+EncodeBridge(id)+" -");
            await Task.Delay(1050);
            Write(DecodeBridge(result));return;
        }
        await Run(action);
    }
    void RefreshToolPlayers(){
        if(!fields.ContainsKey("player")||!fields.ContainsKey("target"))return;
        string selected=fields["player"].Text;
        toolSelection.Text=String.IsNullOrEmpty(selected)?Localization.T("Kein Spieler ausgewählt"):selected;
        toolPlayers.SuspendLayout();while(toolPlayers.Controls.Count>0)toolPlayers.Controls[0].Dispose();
        teleportPlayers.SuspendLayout();while(teleportPlayers.Controls.Count>0)teleportPlayers.Controls[0].Dispose();
        foreach(string name in players.Items.Cast<object>().Select(x=>x.ToString()).Distinct(StringComparer.OrdinalIgnoreCase)){
            var button=new Button(){Name="PlayerChoice"};StyleButton(button,name,Math.Max(84,TextRenderer.MeasureText(name,Font).Width+30),name==selected);button.Click+=(s,e)=>{fields["player"].Text=name;};toolPlayers.Controls.Add(button);Appearance.Apply(button);
            if(name==selected)continue;
            var target=new Button(){Name="PlayerChoice"};StyleButton(target,name,Math.Max(84,TextRenderer.MeasureText(name,Font).Width+30));
            target.Click+=async(s,e)=>{if(String.IsNullOrEmpty(fields["player"].Text)){MessageBox.Show(Localization.T("Bitte einen Spieler auswählen."),Text);return;}fields["target"].Text=name;if(Confirm("Spieler teleportieren?"))await RunTool("teleport");};
            teleportPlayers.Controls.Add(target);Appearance.Apply(target);
        }
        if(toolPlayers.Controls.Count==0)toolPlayers.Controls.Add(LabelFor(Localization.T("Keine Spieler. Bitte aktualisieren.")));
        if(teleportPlayers.Controls.Count==0)teleportPlayers.Controls.Add(LabelFor(Localization.T("Keine weiteren Online-Spieler.")));
        toolPlayers.ResumeLayout(true);teleportPlayers.ResumeLayout(true);
        Appearance.Apply(toolPlayers);Appearance.Apply(teleportPlayers);
    }
    List<Dictionary<string,object>> ToolEntries(Dictionary<string,object> response,string key){
        return response.ContainsKey(key)?((System.Collections.IEnumerable)response[key]).Cast<Dictionary<string,object>>().ToList():new List<Dictionary<string,object>>();
    }
    void PopulateTools(Dictionary<string,object> response){
        skillData=ToolEntries(response,"skills");localVehicleData=ToolEntries(response,"vehicles");regionData=ToolEntries(response,"regions");MergeServerVehicles();
        FillSkills(skillData);
        regionSelect.Items.Clear();foreach(var region in regionData)regionSelect.Items.Add(new ToolChoice(){Name=V(region,"name"),Id=V(region,"name"),Data=region});
        if(regionSelect.Items.Count>0)regionSelect.SelectedIndex=0;
        vehiclePage=0;RenderVehicles();
    }
    static string EncodeBridge(string value){return Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=').Replace('+','-').Replace('/','_');}
    static string DecodeBridge(string result){
        string[] reply=result.Split(new[]{' '},3);if(reply.Length!=3||reply[0]!="ZLE1")throw new Exception(Localization.T("Server-Erweiterung v0.17 oder neuer erforderlich."));
        string decoded=Encoding.UTF8.GetString(Convert.FromBase64String(reply[2]));if(reply[1]!="OK")throw new Exception(decoded=="Unknown operation"?Localization.T("Server-Erweiterung v0.17 oder neuer erforderlich."):decoded);return decoded;
    }
    async Task LoadServerVehicles(){
        if(vehicleLoading||closing||url==null)return;
        vehicleLoading=true;vehicleVerified=false;serverVehicleRows.Clear();vehicleData.Clear();RenderVehicles();if(vehicleRefresh!=null)vehicleRefresh.Enabled=false;
        int revision=connectionGeneration;var entries=new List<Dictionary<string,object>>();
        try{
            for(int offset=0;offset<=10000;offset+=100){
                string decoded=DecodeBridge(await BridgeCommand("zle1 vehicles c2VydmVy - "+EncodeBridge(offset.ToString())));
                if(closing||revision!=connectionGeneration)return;
                var lines=decoded.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
                foreach(string line in lines){var cells=line.Split('\t');if(cells.Length!=4)throw new IOException("Ungültige Fahrzeugliste.");entries.Add(new Dictionary<string,object>{{"id",cells[0]},{"mod",cells[1]},{"model",cells[2]},{"skin",cells[3]}});}
                await Task.Delay(1050);if(closing||revision!=connectionGeneration)return;
                if(lines.Length<100){serverVehicleRows=entries;vehicleVerified=true;serverConnected=true;MergeServerVehicles();Write(entries.Count+" "+Localization.T("Server-Fahrzeuge geladen."));return;}
            }
            throw new IOException("Fahrzeugliste zu groß.");
        }catch(Exception e){if(!closing){Write(e.Message);vehicleCount.Text=Localization.T("Serverliste fehlt");}}
        finally{vehicleLoading=false;if(!closing){vehicleRefresh.Enabled=true;RenderVehicles();}}
    }
    void MergeServerVehicles(){
        vehicleData=new List<Dictionary<string,object>>();if(!vehicleVerified)return;
        var local=localVehicleData.GroupBy(v=>V(v,"id"),StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.ToList(),StringComparer.OrdinalIgnoreCase);
        foreach(var server in serverVehicleRows){
            List<Dictionary<string,object>> choices;local.TryGetValue(V(server,"id"),out choices);
            var matches=choices==null?new List<Dictionary<string,object>>():choices.Where(x=>V(x,"mod").Equals(V(server,"mod"),StringComparison.OrdinalIgnoreCase)).ToList();
            var match=matches.FirstOrDefault(x=>V(x,"model").Equals(V(server,"model"),StringComparison.OrdinalIgnoreCase)&&V(x,"skin").Equals(V(server,"skin"),StringComparison.OrdinalIgnoreCase))??matches.FirstOrDefault();
            if(match==null&&V(server,"mod")=="<untrusted>"&&choices!=null){var exact=choices.Where(x=>V(x,"model").Equals(V(server,"model"),StringComparison.OrdinalIgnoreCase)&&V(x,"skin").Equals(V(server,"skin"),StringComparison.OrdinalIgnoreCase)).ToList();if(exact.Count==1)match=exact[0];}
            string id=V(server,"id");var entry=new Dictionary<string,object>(server);entry["name"]=match==null?id.Substring(id.LastIndexOf('.')+1):V(match,"name");entry["image"]=match==null?null:match["image"];
            vehicleData.Add(entry);
        }
        vehicleData=vehicleData.OrderBy(x=>V(x,"mod")!="Grundspiel").ThenBy(x=>V(x,"name"),StringComparer.CurrentCultureIgnoreCase).ToList();vehiclePage=0;
    }
    void FillSkills(List<Dictionary<string,object>> data){
        string previous=fields["perk"].Text;
        skillList.BeginUpdate();skillList.Items.Clear();
        foreach(var entry in data)skillList.Items.Add(new ToolChoice(){Id=V(entry,"id"),Name=V(entry,"name"),Data=entry});
        skillList.EndUpdate();
        int index=skillList.Items.Cast<ToolChoice>().ToList().FindIndex(x=>x.Id==previous);
        if(skillList.Items.Count>0)skillList.SelectedIndex=index>=0?index:0;
    }
    async Task LoadServerSkills(){
        string player=fields["player"].Text;if(String.IsNullOrWhiteSpace(player)){MessageBox.Show(Localization.T("Bitte einen Spieler auswählen."),Text);return;}
        string encoded=Convert.ToBase64String(Encoding.UTF8.GetBytes(player)).TrimEnd('=').Replace('+','-').Replace('/','_');
        string result=await BridgeCommand("zle1 skills "+encoded+" - MA");
        if(!result.StartsWith("ZLE1 OK "))throw new Exception(Localization.T("Server-Skills konnten nicht geladen werden."));
        string decoded=Encoding.UTF8.GetString(Convert.FromBase64String(result.Substring(8)));
        var list=new List<Dictionary<string,object>>();
        foreach(var line in decoded.Split('\n')){
            var cells=line.Split('\t');if(cells.Length<2)continue;
            var local=skillData.FirstOrDefault(x=>V(x,"id")==cells[0]);
            list.Add(new Dictionary<string,object>{{"id",cells[0]},{"name",local==null?cells[1]:V(local,"name")}});
        }
        if(list.Count>0)FillSkills(list.OrderBy(x=>V(x,"name")).ToList());
    }
    async void RenderVehicles(){
        if(activePage!="Werkzeuge")return;
        int ticket=++vehicleGeneration;string query=vehicleSearch.Text.Trim().ToLowerInvariant();
        var filtered=vehicleData.Where(x=>query.Length==0||(V(x,"name")+" "+V(x,"id")+" "+V(x,"mod")).ToLowerInvariant().Contains(query)).ToList();
        const int pageSize=20;int max=Math.Max(0,(filtered.Count-1)/pageSize);vehiclePage=Math.Max(0,Math.Min(max,vehiclePage));
        var entries=filtered.Skip(vehiclePage*pageSize).Take(pageSize).ToList();vehicleCount.Text=vehicleLoading?Localization.T("Lade …"):!vehicleVerified?Localization.T("Serverliste fehlt"):filtered.Count+" · "+(vehiclePage+1)+"/"+(max+1);vehiclePrev.Enabled=vehicleVerified&&vehiclePage>0;vehicleNext.Enabled=vehicleVerified&&vehiclePage<max;
        fields["vehicle"].Clear();if(vehicleSpawn!=null)vehicleSpawn.Enabled=false;
        vehicleList.BeginUpdate();vehicleList.Items.Clear();vehicleIcons.Images.Clear();
        foreach(var entry in entries){var row=new ListViewItem(V(entry,"name"));row.Tag=entry;row.ToolTipText=V(entry,"id")+" · "+V(entry,"mod")+(entry["image"]==null?"\n"+Localization.T("Kein lokales Fahrzeugbild verfügbar."):"");vehicleList.Items.Add(row);}vehicleList.ShowItemToolTips=true;vehicleList.EndUpdate();
        for(int i=0;i<entries.Count;i++){
            if(IsDisposed||ticket!=vehicleGeneration)return;
            using(var image=await CatalogImage(entries[i],96,64)){
                if(IsDisposed||ticket!=vehicleGeneration)return;
                if(image!=null){using(var thumbnail=new Bitmap(96,64)){using(var g=Graphics.FromImage(thumbnail)){g.Clear(Color.FromArgb(214,221,227));g.DrawImageUnscaled(image,0,0);}vehicleIcons.Images.Add(thumbnail);}vehicleList.Items[i].ImageIndex=vehicleIcons.Images.Count-1;}
            }
        }
    }
    void CreateConsole(){
        var screen=NewScreen("Konsole","RCON-Befehle und Serverantworten");
        var card=Card();screen.Controls.Add(card);var grid=Grid(1,2,"surface");grid.RowStyles.Add(new RowStyle(SizeType.Absolute,64));grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));card.Controls.Add(grid);
        var command=Row();FieldInline(command,"command","",420);Action(command,"RCON senden",async()=>{if(Confirm("Befehl ausführen?"))await Run("console");},140,true);Action(command,"Protokoll leeren",async()=>{log.Clear();await Task.FromResult(0);},140);grid.Controls.Add(command,0,0);
        log.Dock=DockStyle.Fill;log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.Tag="console";grid.Controls.Add(log,0,1);
    }
    void CreateSettings(){
        var screen=NewScreen("Einstellungen","Passe das Erscheinungsbild dauerhaft an");
        var grid=Grid(2,1);grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));screen.Controls.Add(grid);
        var style=Card();grid.Controls.Add(style,0,0);var f=Stack(style);Heading(f,"Erscheinungsbild");Note(f,"Wähle ein Theme, eine Akzentfarbe und die passende Textgröße. Änderungen gelten sofort.",330);
        f.Controls.Add(LabelFor("Theme"));var theme=new ComboBox(){Name="ThemePicker",Width=310,DropDownStyle=ComboBoxStyle.DropDownList};theme.Items.AddRange(Appearance.Themes);theme.SelectedItem=Appearance.Current.Theme;f.Controls.Add(theme);
        var swatches=new FlowLayoutPanel(){Width=310,Height=154,WrapContents=true,Tag="surface",Margin=new Padding(0,4,0,9)};foreach(string name in Appearance.Themes){var preview=new Button(){Text=name,Tag="swatch:"+name,Width=146,Height=37,Margin=new Padding(2,2,4,3)};preview.Click+=(sender,e)=>theme.SelectedItem=name;swatches.Controls.Add(preview);}f.Controls.Add(swatches);
        f.Controls.Add(LabelFor("Schriftgröße"));var fontSize=new NumericUpDown(){Width=310,Minimum=9,Maximum=13,Value=Appearance.Current.FontSize};f.Controls.Add(fontSize);
        f.Controls.Add(LabelFor("Abstände & Item-Icons"));var density=new ComboBox(){Width=310,DropDownStyle=ComboBoxStyle.DropDownList};density.Items.AddRange(new object[]{"Kompakt","Komfortabel","Groß"});density.SelectedItem=Appearance.Current.Density;f.Controls.Add(density);
        Action(f,"Akzentfarbe wählen",async()=>{using(var picker=new ColorDialog(){Color=Appearance.Colors.Accent,FullOpen=true})if(picker.ShowDialog(this)==DialogResult.OK){Appearance.Current.Accent=ColorTranslator.ToHtml(picker.Color);SaveAppearance();ApplyAppearance();}await Task.FromResult(0);},310);
                Action(f,"Hintergrundfarbe wählen",async()=>{using(var picker=new ColorDialog(){Color=Appearance.Colors.Background,FullOpen=true})if(picker.ShowDialog(this)==DialogResult.OK){Appearance.Current.BackgroundColor=ColorTranslator.ToHtml(picker.Color);SaveAppearance();ApplyAppearance();}await Task.FromResult(0);},310);
        Action(f,"Textfarbe wählen",async()=>{using(var picker=new ColorDialog(){Color=Appearance.Colors.Text,FullOpen=true})if(picker.ShowDialog(this)==DialogResult.OK){Appearance.Current.TextColor=ColorTranslator.ToHtml(picker.Color);SaveAppearance();ApplyAppearance();}await Task.FromResult(0);},310);
        Action(f,"Eigene Farben zurücksetzen",async()=>{Appearance.Current.Accent=Appearance.Current.BackgroundColor=Appearance.Current.TextColor="";SaveAppearance();ApplyAppearance();await Task.FromResult(0);},310);
        var prefs=Card();grid.Controls.Add(prefs,1,0);var a=Stack(prefs);Heading(a,"Darstellung");
        a.Controls.Add(LabelFor("Startansicht"));var start=new ComboBox(){Width=286,DropDownStyle=ComboBoxStyle.DropDownList};start.Items.AddRange(new object[]{"Übersicht","Item-Katalog","Spieler","Werkzeuge","Konsole","Einstellungen"});start.SelectedItem=start.Items.Contains(Appearance.Current.StartPage)?Appearance.Current.StartPage:"Übersicht";a.Controls.Add(start);
        a.Controls.Add(LabelFor("Sprache"));var language=new ComboBox(){Width=286,DropDownStyle=ComboBoxStyle.DropDownList};language.Items.AddRange(new object[]{"Deutsch","English"});language.SelectedIndex=Appearance.Current.Language=="en"?1:0;a.Controls.Add(language);var gridMode=new CheckBox(){Text="Item-Katalog als Raster anzeigen",Checked=Appearance.Current.Grid,AutoSize=true,Margin=new Padding(2,15,0,12)};a.Controls.Add(gridMode);
        Heading(a,"Programm");Action(a,"Updates überprüfen",CheckAndInstallUpdate,286,true);Action(a,"Server-JAR installieren",async()=>{using(var dialog=new ServerInstallForm(updates,fields["host"].Text.Trim(),BridgeCommand,fields["port"].Text.Trim()))dialog.ShowDialog(this);await Task.FromResult(0);},286);
                Note(a,"Die gewählte Darstellung bleibt bei einem Neustart und bei Updates erhalten.",285);
        Heading(a,"Version & Updates");
        var autoEditor=new CheckBox(){Text="Editor automatisch aktualisieren",Checked=Appearance.Current.AutoEditorUpdate,AutoSize=true};a.Controls.Add(autoEditor);
        var autoGame=new CheckBox(){Text="Spieldateien automatisch prüfen",Checked=Appearance.Current.AutoGameCheck,AutoSize=true};a.Controls.Add(autoGame);
        localGameStatus.Text="Steam-Spieldateien";localGameStatus.MaximumSize=new Size(286,0);localGameStatus.AutoSize=true;localGameStatus.Tag="muted";a.Controls.Add(localGameStatus);
        Action(a,"Spielversion prüfen",async()=>await CheckGameFiles(true),286);
        language.SelectedIndexChanged+=(sender,e)=>{Appearance.Current.Language=language.SelectedIndex==1?"en":"de";SaveAppearance();ApplyAppearance();if(url!=null&&!scanning){var reload=LoadCatalog();}};
        autoEditor.CheckedChanged+=(sender,e)=>{Appearance.Current.AutoEditorUpdate=autoEditor.Checked;SaveAppearance();};
        autoGame.CheckedChanged+=(sender,e)=>{Appearance.Current.AutoGameCheck=autoGame.Checked;SaveAppearance();gameUpdateTimer.Enabled=autoGame.Checked;};
        theme.SelectedIndexChanged+=(s,e)=>{if(theme.SelectedItem==null)return;Appearance.Current.Theme=theme.SelectedItem.ToString();Appearance.Current.Accent=Appearance.Current.BackgroundColor=Appearance.Current.TextColor="";SaveAppearance();ApplyAppearance();};
        fontSize.ValueChanged+=(s,e)=>{Appearance.Current.FontSize=(int)fontSize.Value;SaveAppearance();ApplyAppearance();};
        density.SelectedIndexChanged+=(s,e)=>{Appearance.Current.Density=density.SelectedItem.ToString();SaveAppearance();ApplyAppearance();RenderCatalog();};
        start.SelectedIndexChanged+=(s,e)=>{Appearance.Current.StartPage=start.SelectedItem.ToString();SaveAppearance();};
        gridMode.CheckedChanged+=(s,e)=>{Appearance.Current.Grid=gridMode.Checked;SaveAppearance();ApplyAppearance();RenderCatalog();};
    }
    internal void SaveAppearance(){try{Appearance.Save();}catch(Exception e){Write("Darstellung konnte nicht gespeichert werden: "+e.Message);}}
    void ApplyAppearance(){
        int size=Appearance.IconSize;
        if(icons.ImageSize.Width!=size){icons.ImageSize=new Size(size,size);}
        catalog.View=View.Details;catalog.Visible=!Appearance.Current.Grid;catalogGrid.Visible=Appearance.Current.Grid;if(Appearance.Current.Grid)catalogGrid.BringToFront();else catalog.BringToFront();
        Appearance.Apply(this);pageTitle.Text=Localization.T(activePage);pageDescription.Text=Localization.T(descriptions[activePage]);ResizeCatalogColumns();
    }
    bool Confirm(string message){return MessageBox.Show(Localization.T(message),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;}
    void Write(string s){if(IsDisposed||closing)return;if(log.TextLength>200000){log.Select(0,log.TextLength-100000);log.SelectedText="";}log.AppendText("["+DateTime.Now.ToString("HH:mm:ss")+"] "+s+Environment.NewLine);}
    async Task CheckAndInstallUpdate(){
        if(working||updating){Write("Bitte laufende Serveranfrage oder Aktualisierung beenden.");return;}
        updating=true;
        try{
            Write("Prüfe GitHub auf neue Versionen …");
            var release=await updates.Latest();
            if(release.Version<=EditorUpdates.VersionFromTag(EditorUpdates.DesktopVersion)){
                Write("Editor ist aktuell ("+EditorUpdates.DesktopVersion+").");
                MessageBox.Show(Localization.T("Der Editor ist auf dem neuesten Stand."),Text);return;
            }
            Write("Lade "+release.Tag+" und prüfe SHA-256 …");
            if(working||Application.OpenForms.Count>1){Write("Bitte laufende Serveranfrage beenden und erneut nach Updates suchen.");return;}
            updateInstalling=true;
            if(!closing&&await updates.InstallDesktop(release)){Write("Update geprüft. Programm wird neu gestartet.");Close();}
        }catch(Exception e){Write("Update: "+e.Message);if(!closing)MessageBox.Show("Update nicht möglich: "+e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}
        finally{updateInstalling=false;updating=false;}
    }
    async Task StartupUpdateCheck(){
        if(updating||closing)return;updating=true;
        try{
            var latest=await updates.Latest();
                        if(!IsDisposed&&!closing&&latest.Version>EditorUpdates.VersionFromTag(EditorUpdates.DesktopVersion)){
                Write("Update "+latest.Tag+" verfügbar.");
                if(Appearance.Current.AutoEditorUpdate&&!working&&Application.OpenForms.Count==1){
                    updateInstalling=true;if(await updates.InstallDesktop(latest)){Close();return;}
                }
            }
        }catch{}finally{updateInstalling=false;updating=false;}
    }
    async Task Start(){
        try{
            runtime=Path.Combine(Path.GetTempPath(),"ZomboidEditor-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(runtime);
            await Task.Run(()=>{foreach(string file in new[]{"editor.js","catalog.js","vehicle-preview.js","index.html"})Launcher.Extract(file,Path.Combine(runtime,file),false);Launcher.Extract("node.exe.gz",Path.Combine(runtime,"node.exe"),true);});
            if(closing){Stop();return;}
            byte[] secret=new byte[32];using(var random=RandomNumberGenerator.Create())random.GetBytes(secret);token=String.Concat(secret.Select(b=>b.ToString("x2")));
            var info=new ProcessStartInfo(Path.Combine(runtime,"node.exe"),"editor.js --no-browser"){WorkingDirectory=runtime,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
            info.EnvironmentVariables["ZOMBOID_EDITOR_LAUNCHER"]=Assembly.GetExecutingAssembly().Location;info.EnvironmentVariables["ZOMBOID_EDITOR_TOKEN"]=token;child=Process.Start(info);child.BeginErrorReadLine();
            var readLine=child.StandardOutput.ReadLineAsync();if(await Task.WhenAny(readLine,Task.Delay(15000))!=readLine)throw new IOException("Zeitlimit beim lokalen Editor-Start.");
            string line=await readLine;var address=Regex.Match(line??"",@"^Zomboid Live Editor: (http://127\.0\.0\.1:[0-9]{1,5})$");if(!address.Success)throw new IOException("Lokaler Editor konnte nicht gestartet werden.");
            url=address.Groups[1].Value;if(closing){Stop();return;}
            status.Text=Localization.T("Bereit");try{await Profile("GET");}catch(Exception profileError){Write("Verbindung: "+profileError.Message);}if(closing)return;var updateCheck=StartupUpdateCheck();try{await LoadCatalog();if(closing)return;await CheckGameFiles(false);if(!closing)gameUpdateTimer.Enabled=Appearance.Current.AutoGameCheck;}catch(Exception catalogError){Write("Katalog: "+catalogError.Message);}
        }catch(Exception e){if(!closing){status.Text=Localization.T("Start fehlgeschlagen");Write(e.Message);}Stop();}
    }
    void Stop(){try{if(child!=null&&!child.HasExited){child.Kill();child.WaitForExit(2000);}}catch{}try{if(runtime!=null)Directory.Delete(runtime,true);}catch{}foreach(var p in pages.Values)p.Dispose();}
    async Task<Dictionary<string,object>> Request(string endpoint,string method,object data=null){
        if(url==null||token==null)throw new Exception("Editor startet noch.");
        using(var web=new WebClient()){web.Proxy=null;web.Encoding=Encoding.UTF8;web.Headers["X-Editor-Token"]=token;web.Headers[HttpRequestHeader.ContentType]="application/json";try{string reply=method=="GET"?await web.DownloadStringTaskAsync(url+endpoint):await web.UploadStringTaskAsync(url+endpoint,method,data==null?"":json.Serialize(data));return json.Deserialize<Dictionary<string,object>>(reply);}catch(WebException e){if(e.Response!=null){using(var reader=new StreamReader(e.Response.GetResponseStream())){var err=json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());throw new Exception(Convert.ToString(err["error"]));}}throw;}}
    }
    Dictionary<string,object> Values(){return fields.ToDictionary(x=>x.Key,x=>(object)x.Value.Text);}
    async Task Profile(string method){var r=await Request("/profile",method,method=="POST"?Values():null);if(method=="GET"&&r.ContainsKey("profile")&&r["profile"]!=null){var p=(Dictionary<string,object>)r["profile"];foreach(string k in new[]{"host","port","password"})fields[k].Text=Convert.ToString(p[k]);Write("Gespeicherte Verbindung geladen.");}else if(method=="POST")Write("Verbindung verschlüsselt gespeichert.");else if(method=="DELETE"){fields["password"].Clear();Write("Gespeicherte Verbindung gelöscht.");}}
    async Task<string> BridgeCommand(string command){
        if(working||updateInstalling)throw new InvalidOperationException("Bitte laufende Anfrage beenden.");
        working=true;
        try{
        var values=Values();values["action"]="console";values["command"]=command;
        var reply=await Request("/api","POST",values);
        return Convert.ToString(reply["result"]);
        }finally{working=false;}
    }
    async Task Run(string action){
        if(working||updateInstalling){Write("Bitte laufende Anfrage beenden.");return;}
        working=true;status.Text=Localization.T("RCON-Anfrage läuft …");
        try{
            var values=Values();values["action"]=action;
            var r=await Request("/api","POST",values);if(closing){working=false;return;}
            string result=Convert.ToString(r["result"]);Write(result);
            if(new[]{"host","port","password"}.Any(key=>fields[key].Text!=Convert.ToString(values[key]))){await Task.Delay(1100);working=false;return;}
            status.Text=Localization.T("RCON antwortet");
            if(action=="players"){
                serverConnected=true;
                string selected=fields["player"].Text;
                players.Items.Clear();
                foreach(string l in result.Split('\n'))if(l.Trim().StartsWith("-")){string name=l.Trim().Substring(1).Trim();if(name.Length>0&&!players.Items.Contains(name))players.Items.Add(name);}
                if(players.Items.Contains(selected))players.SelectedItem=selected;else fields["player"].Clear();
                playerMetric.Text=players.Items.Count.ToString();RefreshToolPlayers();
            }
        }catch(Exception e){if(!closing){status.Text=Localization.T("RCON-Fehler");Write(e.Message);if(action=="players"){serverConnected=false;vehicleVerified=false;serverVehicleRows.Clear();vehicleData.Clear();RenderVehicles();}}}
        await Task.Delay(1100);working=false;
        if(!closing&&action=="players"&&serverConnected&&activePage=="Werkzeuge"&&!vehicleLoading)await LoadServerVehicles();
    }
    async Task LoadCatalog(){if(scanning)return;scanning=true;try{count.Text=Localization.T("Katalog wird lokal geladen …");var r=await Request("/catalog","POST",new {extra=fields["extra"].Text,version=fields["version"].Text,language=Appearance.Current.Language});generation++;catalogRevision++;foreach(var p in pages.Values)p.Dispose();pages.Clear();pageLru.Clear();items=((System.Collections.IEnumerable)r["items"]).Cast<Dictionary<string,object>>().ToList();BuildItemIndex();PopulateTools(r);string selected=mods.SelectedItem==null?"Grundspiel":mods.SelectedItem.ToString();mods.Items.Clear();mods.Items.Add("Grundspiel");mods.Items.Add("Alle Mods");foreach(string m in items.Select(i=>Convert.ToString(i["mod"])).Distinct().Where(x=>x!="Grundspiel").OrderBy(x=>x))mods.Items.Add(m);mods.SelectedItem=mods.Items.Contains(selected)?selected:"Grundspiel";categories.Items.Clear();categories.Items.Add("Alle Kategorien");foreach(string category in items.Select(i=>V(i,"category")).Distinct().OrderBy(x=>x))categories.Items.Add(category);categories.SelectedIndex=0;catalogMetric.Text=items.Count(i=>V(i,"mod")=="Grundspiel").ToString("N0");modMetric.Text=items.Where(i=>V(i,"mod")!="Grundspiel").Select(i=>V(i,"mod")).Distinct().Count().ToString("N0");currentPage=0;RenderCatalog();Write(items.Count(i=>V(i,"mod")=="Grundspiel")+" Grundspiel-Items und "+items.Count(i=>V(i,"mod")!="Grundspiel")+" Mod-Item-Einträge lokal geladen.");}finally{scanning=false;}}
    internal static string V(Dictionary<string,object> item,string key){return Convert.ToString(item[key]);}
    internal List<Dictionary<string,object>> CatalogItems(){return items;}
    void BuildItemIndex(){itemIndex=items.GroupBy(i=>V(i,"id"),StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.ToList(),StringComparer.OrdinalIgnoreCase);}
    internal Dictionary<string,object> FindCatalogItem(string id,string name){
        if(itemIndex.Count==0&&items.Count>0)BuildItemIndex();List<Dictionary<string,object>> candidates;if(!itemIndex.TryGetValue(id,out candidates))return null;var matches=candidates.Where(i=>i.ContainsKey("image")&&i["image"]!=null).ToList();
        return matches.FirstOrDefault(i=>V(i,"name").Equals(name,StringComparison.OrdinalIgnoreCase))??matches.FirstOrDefault(i=>V(i,"mod")=="Grundspiel")??matches.FirstOrDefault();
    }
    async Task CheckGameFiles(bool show){
        if(gameChecking||url==null)return;gameChecking=true;
        try{
            var info=await Request("/gameinfo","GET");
            string build=Convert.ToString(info["buildId"]),version=Convert.ToString(info["version"]);
            localGameStatus.Text=(Appearance.Current.Language=="en"?"Local Steam build: ":"Lokaler Steam-Build: ")+(String.IsNullOrEmpty(build)?"—":build)+(String.IsNullOrEmpty(version)?"":" · "+version);
            if(lastGameBuild!=""&&build!=""&&build!=lastGameBuild){
                Write(Appearance.Current.Language=="en"?"New local game build detected; refreshing catalog.":"Neuer lokaler Spiel-Build erkannt; Katalog wird aktualisiert.");
                if(!scanning)await LoadCatalog();
                var check=StartupUpdateCheck();
            }
            if(build!="")lastGameBuild=build;
            if(show)MessageBox.Show(localGameStatus.Text+"\n"+(Appearance.Current.Language=="en"?"Install dedicated server updates using your hosting platform or SteamCMD.":"Installiere Dedicated-Server-Updates über deine Hosting-Plattform oder SteamCMD."),Text);
        }catch(Exception e){if(show)MessageBox.Show(e.Message,Text);}
        finally{gameChecking=false;}
    }
    void TouchAtlas(int asset){
        pageLru.Remove(asset);pageLru.AddLast(asset);
        long bytes=pages.Values.Sum(x=>(long)x.Width*x.Height*4);
        while(bytes>48L*1024*1024&&pageLru.Count>1){
            int remove=pageLru.First.Value;pageLru.RemoveFirst();Bitmap old;
            if(pages.TryGetValue(remove,out old)){bytes-=(long)old.Width*old.Height*4;pages.Remove(remove);old.Dispose();}
        }
    }
    internal Task<Bitmap> CatalogIcon(Dictionary<string,object> item){return CatalogImage(item,40,40);}
    internal async Task<Bitmap> CatalogImage(Dictionary<string,object> item,int width,int height){
        if(item==null||!item.ContainsKey("image")||item["image"]==null||url==null)return null;
        var img=(Dictionary<string,object>)item["image"];int asset=Convert.ToInt32(img["asset"]),revision=catalogRevision;
        try{
            if(!pages.ContainsKey(asset)){
                using(var web=new WebClient()){
                    web.Proxy=null;web.Headers["X-Editor-Token"]=token;byte[] raw=await web.DownloadDataTaskAsync(url+"/asset/"+asset);
                    if(IsDisposed||revision!=catalogRevision)return null;
                    if(!pages.ContainsKey(asset)){using(var mem=new MemoryStream(raw))using(var bitmap=new Bitmap(mem))pages[asset]=new Bitmap(bitmap);}
                }
            }
            TouchAtlas(asset);Bitmap atlas=pages[asset];
            Rectangle source=img.ContainsKey("w")?new Rectangle(Convert.ToInt32(img["x"]),Convert.ToInt32(img["y"]),Convert.ToInt32(img["w"]),Convert.ToInt32(img["h"])):new Rectangle(0,0,atlas.Width,atlas.Height);
            if(source.Width<=0||source.Height<=0)return null;
            var icon=new Bitmap(width,height);
            using(var g=Graphics.FromImage(icon)){
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                float scale=Math.Min((width-2f)/source.Width,(height-2f)/source.Height);
                int w=Math.Max(1,(int)(source.Width*scale)),h=Math.Max(1,(int)(source.Height*scale));
                g.DrawImage(atlas,new Rectangle((width-w)/2,(height-h)/2,w,h),source,GraphicsUnit.Pixel);
            }
            return icon;
        }catch{return null;}
    }
    async void RenderCatalog(){
        if(activePage!="Item-Katalog"){generation++;return;}int ticket=++generation;string q=fields.ContainsKey("search")?fields["search"].Text.ToLowerInvariant():"";string selected=mods.SelectedItem==null?"Alle Mods":mods.SelectedItem.ToString();
        string category=categories.SelectedItem==null?"Alle Kategorien":categories.SelectedItem.ToString();var filtered=items.Where(i=>(selected=="Alle Mods"||V(i,"mod")==selected)&&(category=="Alle Kategorien"||V(i,"category")==category)&&(q==""||(V(i,"name")+" "+V(i,"id")+" "+V(i,"category")+" "+V(i,"mod")).ToLowerInvariant().Contains(q))).ToList();
        int max=Math.Max(0,(filtered.Count-1)/40);currentPage=Math.Max(0,Math.Min(max,currentPage));count.Text=filtered.Count+" "+Localization.T("Items")+"  |  "+Localization.T("Seite")+" "+(currentPage+1)+"/"+(max+1);prev.Enabled=currentPage>0;next.Enabled=currentPage<max;
        var page=filtered.Skip(currentPage*40).Take(40).ToList();
        bool grid=Appearance.Current.Grid;
        catalog.BeginUpdate();catalog.Items.Clear();icons.Images.Clear();
        catalogGrid.SuspendLayout();while(catalogGrid.Controls.Count>0)catalogGrid.Controls[0].Dispose();selectedTile=null;
        foreach(var i in page){
            var row=new ListViewItem(V(i,"name"));row.Tag=i;row.SubItems.Add(V(i,"mod"));row.SubItems.Add(V(i,"category"));row.SubItems.Add(V(i,"id"));catalog.Items.Add(row);
            if(grid){
                var tile=new CatalogTile(i);catalogGrid.Controls.Add(tile);
                tile.Click+=async(s,e)=>{
                    if(selectedTile!=null&&!selectedTile.IsDisposed){selectedTile.Selected=false;selectedTile.Invalidate();}
                    selectedTile=tile;tile.Selected=true;tile.Invalidate();
                    await SelectCatalogEntry(i,++previewGeneration);
                };
            }
        }
        catalog.EndUpdate();catalogGrid.ResumeLayout(true);
        catalog.Visible=!grid;catalogGrid.Visible=grid;
        if(grid){catalogGrid.BringToFront();catalogGrid.AutoScrollPosition=Point.Empty;}
        else{catalog.BringToFront();catalog.Invalidate();}
        for(int n=0;n<page.Count;n++){
            if(ticket!=generation||IsDisposed)return;
            Bitmap icon=await CatalogIcon(page[n]);
            if(ticket!=generation||IsDisposed){if(icon!=null)icon.Dispose();return;}
            if(icon==null)continue;
            if(grid){((CatalogTile)catalogGrid.Controls[n]).SetIcon(icon);}
            else{using(icon){icons.Images.Add(icon);catalog.Items[n].ImageIndex=icons.Images.Count-1;}}
        }
    }
}

internal sealed class CatalogTile:Control{
    Bitmap icon;
    bool hover;
    internal bool Selected;
    public CatalogTile(Dictionary<string,object> entry){
        Text=EditorForm.V(entry,"name");AccessibleName=Text;AccessibleRole=AccessibleRole.PushButton;
        Size=new Size(142,112);Margin=new Padding(5);Cursor=Cursors.Hand;TabStop=true;Font=new Font("Segoe UI",Appearance.Current.FontSize);
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);
    }
    internal void SetIcon(Bitmap image){if(icon!=null)icon.Dispose();icon=image;Invalidate();}
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
    protected override bool IsInputKey(Keys keyData){if(keyData==Keys.Enter||keyData==Keys.Space)return true;return base.IsInputKey(keyData);}
    protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){OnClick(EventArgs.Empty);e.Handled=true;}else base.OnKeyDown(e);}
    protected override void OnPaint(PaintEventArgs e){
        var p=Appearance.Colors;e.Graphics.Clear(p.Background);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
            int r=12,w=Width-1,h=Height-1;
            path.AddArc(0,0,r,r,180,90);path.AddArc(w-r,0,r,r,270,90);path.AddArc(w-r,h-r,r,r,0,90);path.AddArc(0,h-r,r,r,90,90);path.CloseFigure();
            using(var background=new SolidBrush(Selected?p.Selected:hover?p.Hover:p.Surface))e.Graphics.FillPath(background,path);
            using(var border=new Pen(Selected||Focused?p.Accent:p.Border))e.Graphics.DrawPath(border,path);
        }
        if(icon!=null){int size=Math.Min(46,Appearance.IconSize+8);e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;e.Graphics.DrawImage(icon,new Rectangle((Width-size)/2,8,size,size));}
        else{using(var brush=new SolidBrush(p.Muted))e.Graphics.FillEllipse(brush,Width/2-3,28,6,6);}
        TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(7,57,Width-14,Height-63),p.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    }
    protected override void Dispose(bool disposing){if(disposing&&icon!=null){icon.Dispose();icon=null;}base.Dispose(disposing);}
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
        var top=new FlowLayoutPanel(){Dock=DockStyle.Top,Height=64,MinimumSize=new Size(0,60),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(8),WrapContents=true};
        kind.DropDownStyle=ComboBoxStyle.DropDownList;kind.Items.AddRange(new object[]{"Inventar","Skills","Traits","Gesundheit"});kind.SelectedIndex=0;kind.Width=170;top.Controls.Add(kind);Button load=new Button(){Text="Daten laden",Width=110,Height=29};top.Controls.Add(load);pageLabel.Text="Seite 1";pageLabel.AutoSize=true;top.Controls.Add(pageLabel);previous.Text="‹";next.Text="›";previous.Width=40;next.Width=40;top.Controls.Add(previous);top.Controls.Add(next);savePlayer.Text="Spieler speichern";savePlayer.Width=145;savePlayer.Visible=!player.StartsWith("@");top.Controls.Add(savePlayer);

        list.Dock=DockStyle.Fill;list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.BackColor=Color.FromArgb(28,36,30);list.ForeColor=Color.WhiteSmoke;list.HideSelection=false;
        var bottom=new FlowLayoutPanel(){Dock=DockStyle.Bottom,Height=112,MinimumSize=new Size(0,96),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(8),WrapContents=true};bottom.Controls.Add(valueLabel);value.Width=105;bottom.Controls.Add(value);apply.Text="Anwenden";apply.Width=178;remove.Text="Item entfernen";remove.Width=180;heal.Text="Ganzkörper heilen";heal.Width=145;bottom.Controls.Add(apply);bottom.Controls.Add(remove);add.Text="Item hinzufügen";add.Width=190;bottom.Controls.Add(add);bottom.SetFlowBreak(add,true);bottom.Controls.Add(heal);bulk.Width=180;bulk.Height=30;bottom.Controls.Add(bulk);bottom.Controls.Add(removeNegatives);bottom.SetFlowBreak(removeNegatives,true);message.AutoSize=true;message.MaximumSize=new Size(800,0);message.Text=player.StartsWith("@")?"Offline-Änderungen werden im gespeicherten Charakter hinterlegt. Der Spieler muss offline bleiben.":"Anfragen laufen über die bestehende RCON-Verbindung.";bottom.Controls.Add(message);bottom.SizeChanged+=(sender,e)=>message.MaximumSize=new Size(Math.Max(180,bottom.ClientSize.Width-24),0);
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
        remove.Click+=async(s,e)=>{if(kind.SelectedIndex==0&&list.SelectedItems.Count>0&&MessageBox.Show(Localization.T("Ausgewähltes Item entfernen?"),Text,MessageBoxButtons.YesNo)==DialogResult.Yes)await Change("remove",Convert.ToString(list.SelectedItems[0].Tag),"");};
                add.Click+=async(s,e)=>{
            if(busy||kind.SelectedIndex!=0)return;
            using(var picker=new CatalogPickerForm(editor)){
                if(picker.ShowDialog(this)==DialogResult.OK && !String.IsNullOrEmpty(picker.SelectedItemId))
                    await Change(picker.SelectedQuantity==1?"add":"addMany",picker.SelectedItemId,picker.SelectedQuantity==1?"":picker.SelectedQuantity.ToString());
            }
        };
        bulk.Click+=async(s,e)=>{
            if(busy)return;
            if(kind.SelectedIndex==1&&MessageBox.Show(Localization.T("Alle Fähigkeiten einschließlich modifizierter Skills auf Level 10 setzen?"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                await Change("maxSkills","","");
            else if(kind.SelectedIndex==2){
                bool positiveOnly=removeNegatives.Checked;
                string confirmation=positiveOnly?"Alle positiven Traits aktivieren und negative Traits entfernen? Neutrale Traits bleiben unverändert.":"Alle Traits aktivieren? Auch negative und sich gegenseitig ausschließende Eigenschaften werden aktiviert.";
                if(MessageBox.Show(Localization.T(confirmation),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes)
                    await Change(positiveOnly?"allTraitsPositive":"allTraits","","true");
            }
        };
        heal.Click+=async(s,e)=>{if(kind.SelectedIndex==3&&MessageBox.Show(Localization.T("Spieler vollständig heilen?"),Text,MessageBoxButtons.YesNo)==DialogResult.Yes)await Change("heal","","");};
        SetupColumns();Appearance.Apply(this);Shown+=async(s,e)=>await RefreshData();FormClosed+=(s,e)=>{iconGeneration++;inventoryIcons.Dispose();};
    }
    void SetupColumns(){
        list.Columns.Clear();list.SmallImageList=kind.SelectedIndex==0?inventoryIcons:null;populatingTraits=true;try{list.CheckBoxes=kind.SelectedIndex==2;}finally{populatingTraits=false;}string[][] cols={new[]{"Item","Typ","Zustand","Maximum","Ausgerüstet","ID"},new[]{"ID","Skill","Level","XP"},new[]{"Trait","Trait-Kosten","ID"},new[]{"ID","Körperteil","Gesundheit","Blutung / Infektion (gesamt)","Biss","Kratzer","Wundinfektion"}};
        foreach(string c in cols[kind.SelectedIndex])list.Columns.Add(c,c=="ID"?110:c=="Typ"?190:c=="Item"||c=="Trait"||c=="Skill"||c=="Körperteil"?180:105);
        value.Enabled=kind.SelectedIndex!=3;value.Visible=valueLabel.Visible=apply.Visible=kind.SelectedIndex!=2;remove.Visible=add.Visible=kind.SelectedIndex==0;heal.Visible=kind.SelectedIndex==3;bulk.Visible=kind.SelectedIndex==1||kind.SelectedIndex==2;removeNegatives.Visible=kind.SelectedIndex==2;bulk.Text=Localization.T(kind.SelectedIndex==1?"Alle Skills auf MAX":"Alle Traits auf true");
        apply.Text=Localization.T(new[]{"Zustand setzen","Level setzen","Trait true/false","Körperteil heilen"}[kind.SelectedIndex]);remove.Text=Localization.T("Item entfernen");add.Text=Localization.T("Item hinzufügen");Appearance.FitButton(apply);Appearance.FitButton(remove);Appearance.FitButton(add);Appearance.FitButton(bulk);previous.Visible=next.Visible=pageLabel.Visible=kind.SelectedIndex==0;
    }
    string Encode(string data){return data.Length==0?"-":Convert.ToBase64String(Encoding.UTF8.GetBytes(data)).TrimEnd('=').Replace('+','-').Replace('/','_');}
    async Task<string[]> Send(string action,string key,string v){
        foreach(var part in new[]{player,action,key,v})if(part.Contains("\n")||part.Contains("\r"))throw new Exception("Ungültige Eingabe.");
        string result=await bridge("zle1 "+action+" "+Encode(player)+" "+Encode(key)+" "+Encode(v));
        await Task.Delay(1050);
        if(!result.StartsWith("ZLE1 "))throw new Exception("Server-Erweiterung antwortet nicht. Java-Startargument und Server-Log prüfen.");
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
            message.Text=Localization.T("Lade Spielerdaten …");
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
            pageLabel.Text=Localization.T("Seite")+" "+(offset/100+1);next.Enabled=lines.Length>=100;previous.Enabled=offset>0;
            message.Text=list.Items.Count+" "+Localization.T("Einträge geladen.");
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
    async Task Change(string action,string key,string v){if(busy)return;busy=true;kind.Enabled=false;try{message.Text=Localization.T("Änderung wird übertragen …");await Send(action,key,v);message.Text=Localization.T("Änderung bestätigt. Aktualisiere …");await Task.Delay(1100);}catch(Exception e){message.Text=e.Message;kind.Enabled=true;busy=false;return;}kind.Enabled=true;busy=false;await RefreshData();}
}


internal sealed class SavedPlayersForm : Form {
    readonly Func<string,Task<string>> bridge;
    readonly EditorForm editor;
    readonly ListView list=new ListView();
    readonly Label message=new Label(),page=new Label();
    readonly Button prev=new Button(),next=new Button(),open=new Button(),reload=new Button(),revive=new Button();
    readonly CheckBox zombieClearance=new CheckBox(){Text="Zombie-Bereinigung",AutoSize=true,Margin=new Padding(5,8,12,4)};
    readonly NumericUpDown zombieRadius=new NumericUpDown(){Minimum=1,Maximum=300,Value=100,Width=90};
    int offset;bool busy;
    public SavedPlayersForm(EditorForm parent,Func<string,Task<string>> command){
        Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);editor=parent;bridge=command;Text="Gespeicherte Charaktere der laufenden Welt";Size=new Size(850,610);MinimumSize=new Size(650,460);StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(21,27,23);ForeColor=Color.WhiteSmoke;
        var top=new FlowLayoutPanel(){Dock=DockStyle.Top,Height=64,MinimumSize=new Size(0,60),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(8),WrapContents=true};
        reload.Text="Aktualisieren";reload.Width=125;prev.Text="‹";prev.Width=45;next.Text="›";next.Width=45;page.AutoSize=true;page.Margin=new Padding(8,7,0,0);
        top.Controls.Add(reload);top.Controls.Add(prev);top.Controls.Add(next);top.Controls.Add(page);
        list.Dock=DockStyle.Fill;list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.BackColor=Color.FromArgb(28,36,30);list.ForeColor=Color.WhiteSmoke;list.HideSelection=false;
        foreach(var c in new[]{"ID","Benutzername","Charakter","Slot","Status"})list.Columns.Add(c,c=="ID"||c=="Slot"?65:c=="Status"?115:250);
        var bottom=new FlowLayoutPanel(){Dock=DockStyle.Bottom,Height=88,MinimumSize=new Size(0,72),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(8),WrapContents=true};open.Text="Offline bearbeiten";open.Width=156;bottom.Controls.Add(open);revive.Text="Charakter wiederbeleben";revive.Width=210;bottom.Controls.Add(revive);bottom.SetFlowBreak(revive,true);zombieClearance.Checked=Appearance.Current.RevivalZombieClearance;zombieRadius.Value=Appearance.Current.RevivalZombieRadius;bottom.Controls.Add(zombieClearance);bottom.Controls.Add(new Label(){Text="Radius (m)",AutoSize=true,Margin=new Padding(4,8,4,0)});bottom.Controls.Add(zombieRadius);bottom.SetFlowBreak(zombieRadius,true);message.AutoSize=true;message.MaximumSize=new Size(600,0);message.Text=Localization.T("Online-Spieler über die normale Spielerliste bearbeiten.");bottom.Controls.Add(message);bottom.SizeChanged+=(sender,e)=>message.MaximumSize=new Size(Math.Max(180,bottom.ClientSize.Width-24),0);
        Controls.Add(list);Controls.Add(bottom);Controls.Add(top);
        reload.Click+=async(s,e)=>await LoadSaved();prev.Click+=async(s,e)=>{if(!busy){offset=Math.Max(0,offset-100);await LoadSaved();}};next.Click+=async(s,e)=>{if(!busy){offset+=100;await LoadSaved();}};
        open.Click+=(s,e)=>OpenSelected();list.DoubleClick+=(s,e)=>OpenSelected();
        list.SelectedIndexChanged+=(s,e)=>UpdateActions();revive.Click+=async(s,e)=>await ReviveSelected();
        zombieClearance.CheckedChanged+=(s,e)=>{Appearance.Current.RevivalZombieClearance=zombieClearance.Checked;editor.SaveAppearance();UpdateActions();};
        zombieRadius.ValueChanged+=(s,e)=>{Appearance.Current.RevivalZombieRadius=(int)zombieRadius.Value;editor.SaveAppearance();};
        Appearance.Apply(this);Shown+=async(s,e)=>await LoadSaved();UpdateActions();
    }
    void UpdateActions(){
        string state=list.SelectedItems.Count>0?list.SelectedItems[0].SubItems[4].Text:"";
        open.Enabled=!busy&&state=="Offline";
        revive.Enabled=!busy&&state=="Dead";zombieClearance.Enabled=!busy;zombieRadius.Enabled=!busy&&zombieClearance.Checked;
    }
    static string BuildRevivalCommand(string encoded,bool requireInventory,int radius){
        string value=Convert.ToBase64String(Encoding.UTF8.GetBytes(radius.ToString())).TrimEnd('=').Replace('+','-').Replace('/','_');
        return "zle1 "+(requireInventory?"reviveWithInventoryConfigured":"reviveConfigured")+" "+encoded+" - "+value;
    }
    async Task ReviveSelected(){
        if(busy||list.SelectedItems.Count==0||list.SelectedItems[0].SubItems[4].Text!="Dead")return;
        var selected=list.SelectedItems[0];
        int radius=zombieClearance.Checked?(int)zombieRadius.Value:0;
        if(MessageBox.Show(Localization.T("Diesen Charakter wiederbeleben? Der Spieler muss ausgeloggt bleiben und kann anschließend erneut beitreten.")+"\n"+selected.SubItems[2].Text+"\n"+Localization.T("Zombie-Bereinigung")+" · "+(radius==0?Localization.T("Aus"):radius+" m"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        busy=true;reload.Enabled=false;UpdateActions();
        bool success=false;string outcome="";
        try{
            string encoded=Convert.ToBase64String(Encoding.UTF8.GetBytes("@"+selected.Text)).TrimEnd('=').Replace('+','-').Replace('/','_');
            string result=await bridge(BuildRevivalCommand(encoded,true,radius));
            string[] reply=result.Split(new[]{' '},3);
            if(reply.Length!=3||reply[0]!="ZLE1")throw new Exception(Localization.T("Server-Erweiterung v0.19 oder neuer erforderlich."));
            string decoded=Encoding.UTF8.GetString(Convert.FromBase64String(reply[2]));
            if(reply[1]!="OK"&&decoded=="No matching death inventory backup"){
                if(MessageBox.Show(Localization.T("Keine passende Inventarsicherung vorhanden. Charakter trotzdem ohne Inventarwiederherstellung wiederbeleben?"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)throw new OperationCanceledException(Localization.T("Wiederbelebung abgebrochen."));
                await Task.Delay(1050);
                result=await bridge(BuildRevivalCommand(encoded,false,radius));reply=result.Split(new[]{' '},3);
                if(reply.Length!=3||reply[0]!="ZLE1")throw new Exception(Localization.T("Ungültige Serverantwort."));
                decoded=Encoding.UTF8.GetString(Convert.FromBase64String(reply[2]));
            }
            if(reply[1]!="OK"&&decoded=="Unknown operation")throw new Exception(Localization.T("Server-Erweiterung v0.19 oder neuer erforderlich."));
            if(reply[1]!="OK")throw new Exception(decoded);
            var count=Regex.Match(decoded,@"inventory restored: (\d+) items");
            outcome=count.Success?Localization.T("Charakter wiederbelebt. Inventar wiederhergestellt:")+" "+count.Groups[1].Value+" "+Localization.T("Items"):Localization.T("Charakter wiederbelebt. Keine Inventarsicherung vorhanden.");
            var cleanup=Regex.Match(decoded,@"(\d+)m zombie clearance queued");
            if(decoded.Contains("zombie clearance disabled"))outcome+=" "+Localization.T("Zombie-Bereinigung deaktiviert.");
            else if(cleanup.Success)outcome+=" "+Localization.T("Zombie-Bereinigung vorgemerkt")+" ("+cleanup.Groups[1].Value+" m).";
            else outcome+=" "+Localization.T("Zombie-Bereinigung nicht verfügbar. Server-JAR v0.19 prüfen.");
            success=true;
        }catch(Exception e){message.Text=e.Message;}
        await Task.Delay(1050);
        if(IsDisposed)return;
        busy=false;reload.Enabled=true;UpdateActions();
        if(success){await LoadSaved();if(!IsDisposed)message.Text=outcome;}
    }
    void OpenSelected(){
        if(busy||list.SelectedItems.Count==0)return;
        var selected=list.SelectedItems[0];if(selected.SubItems[4].Text!="Offline"){message.Text=Localization.T("Nur lebende Offline-Charaktere können hier bearbeitet werden.");return;}
        using(var dialog=new LivePlayerForm(editor,"@"+selected.Text,bridge,selected.SubItems[1].Text+" / "+selected.SubItems[2].Text))dialog.ShowDialog(this);
    }
    async Task LoadSaved(){
        if(busy)return;busy=true;reload.Enabled=false;UpdateActions();message.Text=Localization.T("Charakterliste wird gelesen …");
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
            page.Text=Localization.T("Seite")+" "+(offset/100+1);next.Enabled=list.Items.Count==100;prev.Enabled=offset>0;message.Text=list.Items.Count+" "+Localization.T("gespeicherte Charaktere. Wähle einen Offline-Charakter.");
        }catch(Exception e){message.Text=e.Message;}
        await Task.Delay(1050);busy=false;reload.Enabled=true;UpdateActions();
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
    int page,generation;readonly System.Windows.Forms.Timer queryTimer=new System.Windows.Forms.Timer(){Interval=220};
    readonly NumericUpDown quantity=new NumericUpDown(){Minimum=1,Maximum=100,Value=1,Width=85};
    public int SelectedQuantity{get;private set;}
    public string SelectedItemId{get;private set;}
    public CatalogPickerForm(EditorForm editor){
        owner=editor;Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        Text="Item aus Katalog hinzufügen";Size=new Size(880,650);MinimumSize=new Size(680,480);StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(21,27,23);ForeColor=Color.WhiteSmoke;
        var top=new FlowLayoutPanel(){Dock=DockStyle.Top,Height=64,MinimumSize=new Size(0,60),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(8),WrapContents=true};
        top.Controls.Add(new Label(){Text="Suche",AutoSize=true,Margin=new Padding(3,8,3,3)});
        search.Width=260;top.Controls.Add(search);
        mods.Width=220;mods.DropDownStyle=ComboBoxStyle.DropDownList;mods.Items.Add("Grundspiel");mods.Items.Add("Alle Mods");
        foreach(string name in owner.CatalogItems().Select(i=>EditorForm.V(i,"mod")).Distinct().Where(x=>x!="Grundspiel").OrderBy(x=>x))mods.Items.Add(name);
        mods.SelectedIndex=0;top.Controls.Add(mods);
        list.Dock=DockStyle.Fill;list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.HideSelection=false;list.BackColor=Color.FromArgb(28,36,30);list.ForeColor=Color.WhiteSmoke;list.SmallImageList=images;
        list.Columns.Add("Item",250);list.Columns.Add("Mod",170);list.Columns.Add("Kategorie",130);list.Columns.Add("Item-ID",230);
        var bottom=new FlowLayoutPanel(){Dock=DockStyle.Bottom,Height=112,MinimumSize=new Size(0,96),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(8),WrapContents=true};
        prev.Text="Zurück";prev.Width=90;next.Text="Weiter";next.Width=90;count.AutoSize=true;count.Margin=new Padding(8,7,0,0);
        bottom.Controls.Add(prev);bottom.Controls.Add(next);bottom.Controls.Add(count);bottom.SetFlowBreak(count,true);
        bottom.Controls.Add(new Label(){Text="Ausgewählte Item-ID",AutoSize=true,Margin=new Padding(3,8,3,3)});itemId.Width=260;bottom.Controls.Add(itemId);
        bottom.SetFlowBreak(itemId,true);bottom.Controls.Add(new Label(){Text="Anzahl",AutoSize=true,Margin=new Padding(3,8,3,3)});bottom.Controls.Add(quantity);
        add.Text="Item hinzufügen";add.Width=150;add.Height=28;bottom.Controls.Add(add);
        var cancel=new Button(){Text="Abbrechen",Width=110,Height=28,DialogResult=DialogResult.Cancel};bottom.Controls.Add(cancel);
        Controls.Add(list);Controls.Add(bottom);Controls.Add(top);
        AcceptButton=add;CancelButton=cancel;
        queryTimer.Tick+=(s,e)=>{queryTimer.Stop();page=0;Render();};search.TextChanged+=(s,e)=>{queryTimer.Stop();queryTimer.Start();};
        mods.SelectedIndexChanged+=(s,e)=>{page=0;Render();};
        prev.Click+=(s,e)=>{page--;Render();};next.Click+=(s,e)=>{page++;Render();};
        list.SelectedIndexChanged+=(s,e)=>{if(list.SelectedItems.Count>0)itemId.Text=Convert.ToString(list.SelectedItems[0].Tag);};
        list.DoubleClick+=(s,e)=>SelectItem();add.Click+=(s,e)=>SelectItem();
        itemId.TextChanged+=(s,e)=>add.Enabled=!String.IsNullOrWhiteSpace(itemId.Text);
        add.Enabled=false;
        Appearance.Apply(this);Shown+=(s,e)=>{Render();search.Focus();};
        FormClosed+=(s,e)=>{queryTimer.Stop();queryTimer.Dispose();generation++;images.Dispose();};
    }
    void SelectItem(){
        string value=itemId.Text.Trim();
        if(!Regex.IsMatch(value,@"^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$")){MessageBox.Show(Localization.T("Bitte eine gültige Item-ID auswählen."),Text);return;}
        quantity.Value=Math.Max(quantity.Minimum,Math.Min(quantity.Maximum,quantity.Value));SelectedQuantity=(int)quantity.Value;SelectedItemId=value;DialogResult=DialogResult.OK;Close();
    }
    async void Render(){
        int ticket=++generation;
        string query=search.Text.Trim().ToLowerInvariant(),mod=mods.SelectedItem==null?"Grundspiel":mods.SelectedItem.ToString();
        var filtered=owner.CatalogItems().Where(i=>(mod=="Alle Mods"||EditorForm.V(i,"mod")==mod)&&(query.Length==0||(EditorForm.V(i,"name")+" "+EditorForm.V(i,"id")+" "+EditorForm.V(i,"category")+" "+EditorForm.V(i,"mod")).ToLowerInvariant().Contains(query))).ToList();
        const int pageSize=48;
        int max=Math.Max(0,(filtered.Count-1)/pageSize);page=Math.Max(0,Math.Min(page,max));
        var entries=filtered.Skip(page*pageSize).Take(pageSize).ToList();
        count.Text=filtered.Count+" "+Localization.T("Items")+" | "+Localization.T("Seite")+" "+(page+1)+"/"+(max+1);
        if(owner.CatalogItems().Count==0)count.Text=Localization.T("Katalog noch nicht geladen. Item-ID kann manuell eingegeben werden.");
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

















