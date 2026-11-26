using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;
class PackIcon {
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
 static void Main(string[] args) {
  int[] sizes={16,20,24,32,40,48,64,128,256};
  var frames=new List<byte[]>();
  using(var source=Image.FromFile(args[0])) foreach(int size in sizes) {
   using(var bmp=new Bitmap(size,size,PixelFormat.Format32bppArgb)) using(var graphics=Graphics.FromImage(bmp)) using(var stream=new MemoryStream()) {
    graphics.CompositingMode=CompositingMode.SourceCopy;graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;graphics.PixelOffsetMode=PixelOffsetMode.HighQuality;
    graphics.DrawImage(source,new Rectangle(0,0,size,size));
    if(size==256) {bmp.Save(stream,ImageFormat.Png);frames.Add(stream.ToArray());}
    else {
     using(var dib=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)) {
      int stride=((size+31)/32)*4;
      dib.Write(40);dib.Write(size);dib.Write(size*2);dib.Write((ushort)1);dib.Write((ushort)32);dib.Write(0);dib.Write(size*size*4+stride*size);dib.Write(0);dib.Write(0);dib.Write(0);dib.Write(0);
      for(int y=size-1;y>=0;y--) for(int x=0;x<size;x++) {Color p=bmp.GetPixel(x,y);dib.Write(p.A==0?(byte)0:p.B);dib.Write(p.A==0?(byte)0:p.G);dib.Write(p.A==0?(byte)0:p.R);dib.Write(p.A);}
      for(int y=size-1;y>=0;y--) {byte[] row=new byte[stride];for(int x=0;x<size;x++) if(bmp.GetPixel(x,y).A==0) row[x/8]|=(byte)(128>>(x%8));dib.Write(row);}
     }
     frames.Add(stream.ToArray());
    }
   }
  }
  using(var writer=new BinaryWriter(File.Create(args[1]))) {
   writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
   int offset=6+16*sizes.Length;
   for(int i=0;i<sizes.Length;i++) {writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(frames[i].Length);writer.Write(offset);offset+=frames[i].Length;}
   foreach(var frame in frames) writer.Write(frame);
  }
  using(var icon=new Icon(args[1],32,32)) using(var check=icon.ToBitmap()) {
   if(check.GetPixel(0,0).A!=0) throw new Exception("Icon corner must be transparent");
   Console.WriteLine("ICO verified: "+icon.Width+"x"+icon.Height+", "+sizes.Length+" sizes; transparent alpha corner");
  }
 }
}
