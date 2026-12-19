using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Web.Script.Serialization;

internal sealed class AppearanceSettings {
    public string Theme {get;set;}
    public string Accent {get;set;}
    public int FontSize {get;set;}
    public bool Grid {get;set;}
    public string Density {get;set;}
    public string StartPage {get;set;}
    public string Language {get;set;}
    public string BackgroundColor {get;set;}
    public string TextColor {get;set;}
    public bool AutoGameCheck {get;set;}
    public bool AutoEditorUpdate {get;set;}
    public bool RevivalZombieClearance {get;set;}
    public int RevivalZombieRadius {get;set;}
    public AppearanceSettings(){RevivalZombieClearance=true;RevivalZombieRadius=100;Theme="Graphit";Accent="";FontSize=10;Grid=false;Density="Komfortabel";StartPage="Übersicht";Language="de";AutoGameCheck=true;AutoEditorUpdate=true;}
}
internal sealed class Palette {
    public Color Background,Surface,Sidebar,Field,Border,Text,Muted,Accent,AccentText,Hover,Selected;
    static Color C(string hex){return ColorTranslator.FromHtml(hex);}
    public static Palette For(AppearanceSettings settings){
        Palette p;
        switch(settings.Theme){
                        case "Black": p=new Palette(){Background=C("#050505"),Surface=C("#121212"),Sidebar=C("#090909"),Field=C("#080808"),Border=C("#292929"),Text=C("#F4F4F5"),Muted=C("#A7A7AD"),Accent=C("#78DFB6"),Hover=C("#202020"),Selected=C("#243E33")};break;
            case "Oliv": p=new Palette(){Background=C("#151B17"),Surface=C("#202A23"),Sidebar=C("#1A221D"),Field=C("#111812"),Border=C("#34473A"),Text=C("#E8EEE7"),Muted=C("#A7B9AB"),Accent=C("#B5D48A"),Hover=C("#2B392E"),Selected=C("#344A37")};break;
            case "Mitternacht":p=new Palette(){Background=C("#101521"),Surface=C("#182234"),Sidebar=C("#131B2B"),Field=C("#111A2A"),Border=C("#31435D"),Text=C("#EEF3FB"),Muted=C("#9EB0CB"),Accent=C("#8AB4F8"),Hover=C("#243249"),Selected=C("#31476B")};break;
            case "Hell":p=new Palette(){Background=C("#EEF2F6"),Surface=C("#FFFFFF"),Sidebar=C("#F8FAFC"),Field=C("#F4F7FA"),Border=C("#D5DCE5"),Text=C("#192634"),Muted=C("#576A7E"),Accent=C("#087E78"),Hover=C("#E6EEF2"),Selected=C("#CBECE8")};break;
            default:p=new Palette(){Background=C("#12171D"),Surface=C("#1C242E"),Sidebar=C("#172029"),Field=C("#111920"),Border=C("#334250"),Text=C("#E8EEF4"),Muted=C("#97A9B9"),Accent=C("#5DD6BD"),Hover=C("#283643"),Selected=C("#28524D")};break;
        }
        try{if(!String.IsNullOrEmpty(settings.Accent))p.Accent=C(settings.Accent);}catch{}
        try{if(!String.IsNullOrEmpty(settings.BackgroundColor))p.Background=C(settings.BackgroundColor);}catch{}
        try{if(!String.IsNullOrEmpty(settings.TextColor))p.Text=C(settings.TextColor);}catch{}
        double brightness=(p.Accent.R*0.299+p.Accent.G*0.587+p.Accent.B*0.114);
        p.AccentText=brightness>145?C("#10201F"):Color.White;
        return p;
    }
}
internal static class Appearance {
    internal static readonly string[] Themes={"Graphit","Black","Oliv","Mitternacht","Hell"};
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    static readonly string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZomboidLiveEditor","appearance.json");
    static readonly HashSet<ListView> styledLists=new HashSet<ListView>();
    static readonly HashSet<ComboBox> styledCombos=new HashSet<ComboBox>();
    static readonly HashSet<Control> rounded=new HashSet<Control>();
    static readonly Dictionary<Button,Size> buttonSizes=new Dictionary<Button,Size>();
    internal static AppearanceSettings Current=Load();
    internal static Palette Colors{get{return Palette.For(Current);}}
    internal static int IconSize{get{return Current.Density=="Kompakt"?32:Current.Density=="Groß"?48:40;}}
    static AppearanceSettings Load(){
        try{
            if(File.Exists(FilePath)){
                var result=json.Deserialize<AppearanceSettings>(File.ReadAllText(FilePath));
                if(result!=null){
                    if(!Themes.ContainsValue(result.Theme))result.Theme="Graphit";
                    if(result.Language!="en")result.Language="de";result.FontSize=Math.Max(9,Math.Min(13,result.FontSize));
                    if(!new[]{"Kompakt","Komfortabel","Groß"}.ContainsValue(result.Density))result.Density="Komfortabel";
                    result.RevivalZombieRadius=Math.Max(1,Math.Min(300,result.RevivalZombieRadius));return result;
                }
            }
        }catch{}
        return new AppearanceSettings();
    }
    static bool ContainsValue(this string[] values,string input){return Array.IndexOf(values,input)>=0;}
    internal static void Save(){Directory.CreateDirectory(Path.GetDirectoryName(FilePath));File.WriteAllText(FilePath,json.Serialize(Current));}
    internal static void Apply(Control root){
        var colors=Colors;
        Localization.Apply(root);ApplyOne(root,colors);
    }
    static Font NewFont(Control control,float size,FontStyle style){return new Font(control.Font.Name,size,style);}
    static void ApplyOne(Control c,Palette p){
        string role=Convert.ToString(c.Tag);
        if(c is Form){c.BackColor=p.Background;c.ForeColor=p.Text;}
        else if(c is Panel||c is TableLayoutPanel||c is FlowLayoutPanel){
            c.BackColor=role=="background"?p.Background:role=="sidebar"?p.Sidebar:p.Surface;c.ForeColor=p.Text;if(role=="card")Round(c,14);
        }else if(c is TextBox){
            c.BackColor=p.Field;c.ForeColor=p.Text;
            var text=(TextBox)c;text.BorderStyle=BorderStyle.FixedSingle;
            if(role=="console")text.Font=new Font("Consolas",Current.FontSize);
            else text.Font=NewFont(c,Current.FontSize,FontStyle.Regular);
                }else if(c is ComboBox){
            var box=(ComboBox)c;box.BackColor=p.Field;box.ForeColor=p.Text;box.Font=NewFont(c,Current.FontSize,FontStyle.Regular);box.FlatStyle=FlatStyle.Flat;box.DrawMode=DrawMode.OwnerDrawFixed;box.ItemHeight=Math.Max(22,box.Font.Height+7);
            if(styledCombos.Add(box)){box.DrawItem+=DrawCombo;box.Disposed+=(sender,e)=>styledCombos.Remove(box);}
        }else if(c is NumericUpDown||c is ListBox){
            c.BackColor=p.Field;c.ForeColor=p.Text;c.Font=NewFont(c,Current.FontSize,FontStyle.Regular);
        }else if(c is ListView){
            var list=(ListView)c;list.BackColor=p.Field;list.ForeColor=p.Text;list.Font=NewFont(c,Current.FontSize,FontStyle.Regular);list.BorderStyle=BorderStyle.None;
            if(styledLists.Add(list)){list.DrawColumnHeader+=DrawHeader;list.DrawItem+=DrawItem;list.DrawSubItem+=DrawCell;list.Resize+=(sender,e)=>FillLastColumn(list);list.Disposed+=(s,e)=>styledLists.Remove(list);}
            list.OwnerDraw=list.View==View.Details;
            list.Invalidate();
        }else if(c is Button){
            var b=(Button)c;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=1;b.FlatAppearance.BorderColor=p.Border;b.FlatAppearance.MouseOverBackColor=p.Hover;b.FlatAppearance.MouseDownBackColor=p.Selected;
            b.Font=NewFont(c,Current.FontSize,role=="primary"||role=="nav-active"?FontStyle.Bold:FontStyle.Regular);FitButton(b);Round(b,8);
                        if(role.StartsWith("swatch:")){
                string name=role.Substring(7);var preview=Palette.For(new AppearanceSettings(){Theme=name});
                b.BackColor=preview.Surface;b.ForeColor=preview.Text;b.FlatAppearance.BorderColor=name==Current.Theme?p.Accent:preview.Border;b.FlatAppearance.BorderSize=name==Current.Theme?2:1;b.FlatAppearance.MouseOverBackColor=preview.Hover;
            }else if(role=="primary"){b.BackColor=p.Accent;b.ForeColor=p.AccentText;b.FlatAppearance.BorderColor=p.Accent;b.FlatAppearance.MouseOverBackColor=ControlPaint.Light(p.Accent,.15f);b.FlatAppearance.MouseDownBackColor=ControlPaint.Dark(p.Accent,.1f);}
            else if(role=="nav-active"){b.BackColor=p.Selected;b.ForeColor=p.Text;b.FlatAppearance.BorderColor=p.Accent;}
            else if(role=="nav"){b.BackColor=p.Sidebar;b.ForeColor=p.Muted;b.FlatAppearance.BorderSize=0;}
            else{b.BackColor=p.Surface;b.ForeColor=p.Text;}
        }else if(c is Label){
            c.BackColor=Color.Transparent;c.ForeColor=role=="muted"?p.Muted:role=="accent"?p.Accent:p.Text;
            float size=role=="title"?Current.FontSize+13:role=="heading"?Current.FontSize+5:role=="section"?Current.FontSize+2:role=="metric"?Current.FontSize+13:Current.FontSize;
            c.Font=NewFont(c,size,role=="title"||role=="heading"||role=="section"||role=="metric"?FontStyle.Bold:FontStyle.Regular);
        }else if(c is CheckBox){c.BackColor=Color.Transparent;c.ForeColor=p.Text;c.Font=NewFont(c,Current.FontSize,FontStyle.Regular);}
        foreach(Control child in c.Controls)ApplyOne(child,p);
    }
    internal static void FitButton(Button b){
        Size original;
        if(!buttonSizes.TryGetValue(b,out original)){
            original=b.Size;buttonSizes[b]=original;
            b.Disposed+=(sender,e)=>buttonSizes.Remove(b);b.Paint+=DrawDisabledButton;
        }
        var measured=TextRenderer.MeasureText(b.Text,b.Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
        int height=Math.Max(38,Math.Max(measured.Height,b.Font.Height)+16);
        int width=Math.Max(42,measured.Width+22);
        b.AutoSize=false;b.Padding=new Padding(8,0,8,0);
        b.MinimumSize=new Size(width,height);
        b.Size=new Size(Math.Max(original.Width,width),Math.Max(original.Height,height));
        b.UseCompatibleTextRendering=false;
    }
    static void DrawDisabledButton(object sender,PaintEventArgs e){
        var b=(Button)sender;if(b.Enabled)return;
        var p=Colors;
        using(var fill=new SolidBrush(p.Surface))e.Graphics.FillRectangle(fill,b.ClientRectangle);
        using(var line=new Pen(p.Border))e.Graphics.DrawRectangle(line,0,0,b.Width-1,b.Height-1);
        TextRenderer.DrawText(e.Graphics,b.Text,b.Font,b.ClientRectangle,p.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    }
    static void FillLastColumn(ListView list){
        if(list.View!=View.Details||list.Columns.Count==0||list.ClientSize.Width<150)return;
        int other=0;for(int i=0;i<list.Columns.Count-1;i++)other+=list.Columns[i].Width;
        int width=list.ClientSize.Width-other-1;
        if(width>=80&&width!=list.Columns[list.Columns.Count-1].Width)list.Columns[list.Columns.Count-1].Width=width;
    }
    static void Round(Control control,int radius){
        if(rounded.Add(control)){
            control.SizeChanged+=(sender,e)=>SetRound(control,radius);
            control.Disposed+=(sender,e)=>rounded.Remove(control);
        }
        SetRound(control,radius);
    }
    static void SetRound(Control c,int radius){
        if(c.Width<radius*2||c.Height<radius*2)return;
        using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
            int d=radius*2,w=c.Width,h=c.Height;
            path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);path.CloseFigure();
            Region old=c.Region;c.Region=new Region(path);if(old!=null)old.Dispose();
        }
    }
    static void DrawCombo(object sender,DrawItemEventArgs e){
        var box=(ComboBox)sender;var p=Colors;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        using(var brush=new SolidBrush(selected?p.Selected:p.Field))e.Graphics.FillRectangle(brush,e.Bounds);
        string text=Localization.T(e.Index>=0&&e.Index<box.Items.Count?box.GetItemText(box.Items[e.Index]):box.Text);
        TextRenderer.DrawText(e.Graphics,text,box.Font,new Rectangle(e.Bounds.X+7,e.Bounds.Y,e.Bounds.Width-10,e.Bounds.Height),p.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
    }
    static void DrawHeader(object sender,DrawListViewColumnHeaderEventArgs e){
        var p=Colors;
        using(var brush=new SolidBrush(p.Surface))e.Graphics.FillRectangle(brush,e.Bounds);
        using(var pen=new Pen(p.Border))e.Graphics.DrawLine(pen,e.Bounds.Left,e.Bounds.Bottom-1,e.Bounds.Right,e.Bounds.Bottom-1);
        var rect=new Rectangle(e.Bounds.X+10,e.Bounds.Y,e.Bounds.Width-14,e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics,Localization.T(e.Header.Text),((ListView)sender).Font,rect,p.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
    }
    static void DrawItem(object sender,DrawListViewItemEventArgs e){if(((ListView)sender).View!=View.Details)e.DrawDefault=true;}
    static void DrawCell(object sender,DrawListViewSubItemEventArgs e){
        var l=(ListView)sender;var p=Colors;
        Color back=e.Item.Selected?p.Selected:(e.ItemIndex%2==0?p.Field:p.Background);
        using(var brush=new SolidBrush(back))e.Graphics.FillRectangle(brush,e.Bounds);
        int x=e.Bounds.X+10;
        if(e.ColumnIndex==0){
            if(l.CheckBoxes){
                var r=new Rectangle(e.Bounds.X+3,e.Bounds.Y+(e.Bounds.Height-14)/2,14,14);
                using(var brush=new SolidBrush(e.Item.Checked?p.Accent:p.Surface))e.Graphics.FillRectangle(brush,r);
                using(var pen=new Pen(e.Item.Checked?p.Accent:p.Muted))e.Graphics.DrawRectangle(pen,r);
                if(e.Item.Checked){using(var pen=new Pen(p.AccentText,2))e.Graphics.DrawLines(pen,new[]{new Point(r.X+3,r.Y+7),new Point(r.X+6,r.Y+10),new Point(r.X+12,r.Y+3)});}
                x=e.Bounds.X+23;
            }
            if(l.SmallImageList!=null&&e.Item.ImageIndex>=0&&e.Item.ImageIndex<l.SmallImageList.Images.Count){
                using(Image image=l.SmallImageList.Images[e.Item.ImageIndex]){
                    int height=Math.Min(l.SmallImageList.ImageSize.Height,e.Bounds.Height-4);
                    int width=Math.Max(1,l.SmallImageList.ImageSize.Width*height/l.SmallImageList.ImageSize.Height);
                    e.Graphics.DrawImage(image,new Rectangle(x,e.Bounds.Y+(e.Bounds.Height-height)/2,width,height));x+=width+8;
                }
            }
        }
        Color text=e.ColumnIndex==0?p.Text:p.Muted;
        var bounds=new Rectangle(x,e.Bounds.Y,Math.Max(0,e.Bounds.Right-x-7),e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics,Localization.T(e.SubItem.Text),l.Font,bounds,text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
        using(var pen=new Pen(p.Border))e.Graphics.DrawLine(pen,e.Bounds.Left,e.Bounds.Bottom-1,e.Bounds.Right,e.Bounds.Bottom-1);
    }
}







