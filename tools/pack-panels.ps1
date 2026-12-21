param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Join-Path (Split-Path $PSScriptRoot) 'art/source'
$target = Join-Path $root 'baiye_cryogenic_pantry'
# Atlas import. All source coordinates are measured on the approved 1086x1448 canvas.
$refs=@('System.Drawing.Common','System.Drawing.Primitives','System.Runtime') + @(Get-ChildItem "$PSHOME/System.Private.Windows*.dll" | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
public static class PantryAtlas {
 static Bitmap art;
 static string output;
 static SolidBrush Ink(string hex) => new SolidBrush(Color.FromArgb(255,Convert.ToInt32(hex,16)>>16,(Convert.ToInt32(hex,16)>>8)&255,Convert.ToInt32(hex,16)&255));
 static void Sprite(string name,int x,int y,int w,int h,Action<Graphics> draw) {
   using(var bitmap=new Bitmap(w,h)){
     using(var g=Graphics.FromImage(bitmap)){
       g.SmoothingMode=SmoothingMode.AntiAlias;
       g.TranslateTransform(-x,-y); draw(g);
     }
     int padY=name=="body"?2:4;
     using(var small=new Bitmap(bitmap,w/2,h/2))
     // Symmetric UV gutter preserves the pivot and visible dimensions.
     using(var packed=new Bitmap(small.Width+8,small.Height+2*padY)) {
       for(int j=0;j<small.Height;j++) for(int i=0;i<small.Width;i++) {
         Color pixel=small.GetPixel(i,j);
         if(pixel.A>4) packed.SetPixel(i+4,j+padY,pixel);
       }
       packed.Save(Path.Combine(output,name+"_0.png"),ImageFormat.Png);
     }
   }
 }
 public static void Pack(string file,string folder) {
   output=folder;
   using(art=new Bitmap(file)){
     if(art.Width!=1086||art.Height!=1448)throw new Exception("Incorrect pantry source");
     Point[] door={new Point(196,391),new Point(255,311),new Point(477,294),new Point(667,319),new Point(710,422),new Point(710,526),new Point(739,551),new Point(739,887),new Point(719,904),new Point(719,975),new Point(645,1075),new Point(265,1075),new Point(187,1009),new Point(187,380)};
     Sprite("body",112,60,864,1368,g=>{
       g.DrawImageUnscaled(art,0,0);
       g.FillPolygon(Ink("263747"),door);
       g.FillPolygon(Ink("445F72"),new Point[]{new Point(226,432),new Point(280,360),new Point(624,360),new Point(682,427),new Point(682,940),new Point(615,1010),new Point(280,1010),new Point(226,953)});
       g.FillPolygon(Ink("547D8C"),new Point[]{new Point(245,455),new Point(302,398),new Point(609,398),new Point(640,435),new Point(640,932),new Point(600,976),new Point(286,976),new Point(245,938)});
       foreach(int y in new[]{594,722,870}){
          g.FillRectangle(Ink("2A404D"),245,y,428,34);
          g.FillRectangle(Ink("93B2BC"),245,y+4,428,20);
          g.FillRectangle(Ink("CCDEDB"),245,y+4,428,5);
       }
       g.FillRectangle(Ink("293343"),608,161,117,39);
       g.FillEllipse(Ink("20313B"),452,1098,214,214);
       g.FillRectangle(Ink("759DB0"),845,511,68,151);
       g.FillRectangle(Ink("273547"),839,797,72,70);
       g.FillRectangle(Ink("94BACB"),840,931,60,77);
     });
     Sprite("door",186,294,560,782,g=>{
       using(var path=new GraphicsPath()){
         path.AddPolygon(door);g.SetClip(path);g.DrawImageUnscaled(art,0,0);
         // Open the window in the door sprite. Shelves stay in the fixed rack.
         g.CompositingMode=CompositingMode.SourceCopy;
         using(var glass=new GraphicsPath()){
           glass.AddArc(298,411,166,166,180,90);glass.AddArc(398,411,166,166,270,90);
           glass.AddArc(398,784,166,166,0,90);glass.AddArc(298,784,166,166,90,90);
           glass.CloseFigure();g.FillPath(Brushes.Transparent,glass);
         }
         // The hinge is separately anchored to the casing.
         g.FillRectangle(Ink("E6EBF1"),186,446,64,126);
         g.FillRectangle(Ink("E6EBF1"),186,779,64,112);
       }
     });
     Sprite("hinges",144,420,146,512,g=>{
        g.SetClip(new Rectangle(144,420,146,183));g.DrawImageUnscaled(art,0,0);
        g.SetClip(new Rectangle(144,761,146,171));g.DrawImageUnscaled(art,0,0);
     });
     // Select foreground within each shelf, excluding the cool window backing.
     foreach(var r in new[]{new Rectangle(322,466,210,128),new Rectangle(318,644,230,78),new Rectangle(334,770,214,100)}){
       string id=r.Top==466?"stock3":r.Top==644?"stock2":"stock1";
       Sprite(id,r.X,r.Y,r.Width,r.Height,g=>{
         using(var food=art.Clone(r,PixelFormat.Format32bppArgb)){
           for(int y=0;y<r.Height;y++)for(int x=0;x<r.Width;x++){
             Color c=food.GetPixel(x,y);
             if(c.G-c.R>19 && c.B>=c.G && c.G>85)food.SetPixel(x,y,Color.Transparent);
           }
           g.DrawImageUnscaled(food,r.X,r.Y);
         }
       });
     }
     Sprite("frost",298,406,266,552,g=>{
         using(var p=new GraphicsPath()){
           p.AddPolygon(new Point[]{new Point(306,494),new Point(326,451),new Point(358,422),new Point(455,418),new Point(364,458)});
           p.AddPolygon(new Point[]{new Point(311,838),new Point(329,903),new Point(383,943),new Point(341,933),new Point(310,895)});
           p.AddPolygon(new Point[]{new Point(457,941),new Point(515,905),new Point(557,890),new Point(521,931)});
           g.SetClip(p);
           using(var frost=art.Clone(new Rectangle(298,406,266,552),PixelFormat.Format32bppArgb)){
             for(int y=0;y<frost.Height;y++)for(int x=0;x<frost.Width;x++){
               if(frost.GetPixel(x,y).R<151)frost.SetPixel(x,y,Color.Transparent);
             }
             g.DrawImageUnscaled(frost,298,406);
           }
         }
     });
     Sprite("rotor",451,1097,216,216,g=>{
       g.TranslateTransform(559,1205);
       for(int i=0;i<4;i++){g.FillPie(Ink("4FBAC0"),-95,-95,190,190,7,59);g.RotateTransform(90);}
     });
     Sprite("guard",439,1085,240,240,g=>{
       using(var p=new Pen(Ink("20232A"),19)){
          g.DrawLine(p,478,1126,640,1288);g.DrawLine(p,478,1288,640,1126);
          p.Color=Color.Ivory;p.Width=8;g.DrawLine(p,478,1126,640,1288);g.DrawLine(p,478,1288,640,1126);
       }
       g.FillEllipse(Ink("20232A"),521,1167,76,76);g.FillEllipse(Ink("ECEBE5"),528,1174,62,62);
     });
     Sprite("nozzle",836,788,80,86,g=>g.DrawImageUnscaled(art,0,0));
     Sprite("liquid",845,543,68,118,g=>g.FillRectangle(Ink("9967AF"),845,543,68,118));
     Sprite("bottle",840,931,60,78,g=>g.FillRectangle(Ink("AE7AC1"),840,931,60,78));
     Sprite("level0",0,0,22,32,g=>g.FillRectangle(Ink("85DFD2"),0,0,22,32));
     Sprite("status",0,0,24,10,g=>g.FillEllipse(Ink("94F5DE"),0,0,24,10));
   }
 }
}
'@
[PantryAtlas]::Pack((Join-Path $root 'pantry-v3.png'),$target)
