using SingularityDesktop;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed class ClothOverlay : Form
{
    const int NX=38, NY=28, MediaSize=768, TileW=656, TileH=288, CropX=56, CropY=240, MediaFrames=144;
    readonly Rectangle viewport, window;readonly bool fragmented;readonly Func<Rectangle,bool> centralHoleVisible;
    readonly PointF sink;
    readonly Bitmap frame; Bitmap? nativeFrame; readonly CloseFrameStore holeFrames; readonly bool ownHoleFrames; readonly float scale; readonly int[] xMap; readonly uint[] xWeights, rowA, rowB;
    readonly Stopwatch clock=new();
    readonly WindSeed[] wind;
    readonly record struct WindSeed(float Angle,float Radius,float Phase,float Rate,float Width,float Twist);
    internal static double DurationForSpeed(int speed)
    {
        int s=Math.Clamp(speed,1,200);
        // Preserve the former 50% duration and bound the high and low ends.
        return s<=50?2.7+3.8*Math.Pow((50-s)/49.0,1.35):2.7/(1+(s-50)/150.0);
    }
    internal static double DevourDurationForSpeed(int speed)=>Math.Clamp(2.2*100/Math.Clamp(speed,1,200),1.1,6.5);
    readonly double duration, maxDeadline;
    double deadline, completedAt=-1;
    const double MinJoinTime=.82, TailTime=.18;
    readonly System.Windows.Forms.Timer tick=new(){Interval=15};
    readonly List<Cloth> cloths=new();
    readonly Vertex[,] mesh=new Vertex[NX+1,NY+1];
    sealed class Cloth(Bitmap image,Rectangle bounds,double start,double end)
    {
        internal readonly Bitmap Image=image;
        internal readonly Rectangle Bounds=bounds;
        internal double SegmentStart=start, SegmentEnd=end;
        internal float StartProgress,LastProgress;
        internal bool Gone;
        internal float ProgressAt(double now)=>Math.Max(LastProgress,StartProgress+(1-StartProgress)*(float)Math.Clamp((now-SegmentStart)/Math.Max(.001,SegmentEnd-SegmentStart),0,1));
        internal void Retime(double now,double end)
        {
            StartProgress=ProgressAt(now);LastProgress=StartProgress;SegmentStart=now;SegmentEnd=end;
        }
    }
    internal int RetainedClothCount=>cloths.Count;
    internal long RetainedBytes=>cloths.Sum(c=>(long)c.Bounds.Width*c.Bounds.Height*4);
    internal int LiveClothCount=>cloths.Count(c=>!c.Gone);
    internal double SessionDeadline=>deadline;
    IntPtr memory, dib, old, pixels;
    bool finished,absorbed;
    public bool Finished=>finished;
    internal event Action? Absorbed;
    internal bool ClothAbsorbed=>absorbed;
    struct Vertex{public float X,Y,U,V,Light;public Vertex(float x,float y,float u,float v,float light){X=x;Y=y;U=u;V=v;Light=light;}}
    public ClothOverlay(Bitmap image,Rectangle bounds,Point anchor,int speed,CloseFrameStore? sharedFrames=null,bool fragmented=false,Func<Rectangle,bool>? centralHoleVisible=null)
    {
        window=bounds;this.fragmented=fragmented;this.centralHoleVisible=centralHoleVisible??(_=>false);
        duration=fragmented?DevourDurationForSpeed(speed):DurationForSpeed(speed);
        deadline=duration;maxDeadline=Math.Min(7.0,duration+1.45);
        cloths.Add(new Cloth(image,bounds,0,deadline));
        var screen=Screen.FromPoint(anchor).Bounds;
        // One transparent full-monitor compositor accommodates windows anywhere on this monitor.
        var local=Rectangle.Intersect(Rectangle.Union(bounds,new Rectangle(anchor.X-200,anchor.Y-200,400,400)),screen);
        viewport=screen;
        scale=Math.Min(1f,960f/Math.Max(viewport.Width,viewport.Height));
        float diameter=Math.Clamp(MathF.Sqrt(bounds.Width*(float)bounds.Height)*.31f,230,410);
        int mx=Math.Min(local.Width/2,(int)(diameter*.30f)),my=Math.Min(local.Height/2,(int)(diameter*.25f));
        sink=new((local.Left-viewport.Left+Math.Clamp(anchor.X-local.X-18,mx,local.Width-mx))*scale,
                 (local.Top-viewport.Top+Math.Clamp(anchor.Y-local.Y+27,my,local.Height-my))*scale);
        if(fragmented)sink=new(viewport.Width*scale/2,viewport.Height*scale/2);
        ownHoleFrames=sharedFrames==null;holeFrames=sharedFrames??LoadHoleFrames();
        var rng=new Random(0x53494E47);
        float direction=MathF.Atan2(bounds.Top+bounds.Height*.5f-viewport.Top-sink.Y/scale,bounds.Left+bounds.Width*.5f-viewport.Left-sink.X/scale);
        float extent=MathF.Sqrt(bounds.Width*(float)bounds.Width+bounds.Height*(float)bounds.Height);
        wind=Enumerable.Range(0,56).Select(i=>{
            float f()=>(float)rng.NextDouble();
            float angle=i<43?direction+(f()-.5f)*2.15f:f()*MathF.Tau;
            return new WindSeed(angle,Math.Clamp(extent*(.16f+f()*.42f),130,900),f(),.48f+f()*.42f,.7f+f()*1.1f,.65f+f()*.55f);
        }).ToArray();
        frame=new Bitmap(Math.Max(1,(int)(viewport.Width*scale)),Math.Max(1,(int)(viewport.Height*scale)),PixelFormat.Format32bppPArgb);
        xMap=new int[viewport.Width];xWeights=new uint[viewport.Width];rowA=new uint[viewport.Width];rowB=new uint[viewport.Width];
        for(int x=0;x<viewport.Width;x++){float sx=Math.Clamp((x+.5f)*frame.Width/viewport.Width-.5f,0,frame.Width-1);xMap[x]=(int)sx;xWeights[x]=(uint)((sx-xMap[x])*256);}
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Bounds=viewport;TopMost=true;
        tick.Tick+=(_,_)=>{try{RenderAt(clock.Elapsed.TotalSeconds);if(absorbed&&clock.Elapsed.TotalSeconds>=completedAt+TailTime)Finish();}catch{Finish();}};
    }
    // Immediate admission, preserving the first sink and each cloth's current geometry.
    internal bool TryAdd(Bitmap image,Rectangle bounds)
    {
        if(fragmented||finished||absorbed||!viewport.Contains(bounds)||cloths.Count>=WindowCloseAnimation.MaxWaiting+1||
            RetainedBytes+(long)bounds.Width*bounds.Height*4>WindowCloseAnimation.MaxWaitingBytes)return false;
        double now=clock.Elapsed.TotalSeconds;
        if(now>maxDeadline-.32)return false;
        // Later windows use only the remaining session time. Extend modestly when needed,
        // never restart the existing mesh or the black-hole media clock.
        double next=Math.Min(maxDeadline,Math.Max(deadline+.14,now+MinJoinTime));
        foreach(var cloth in cloths)if(!cloth.Gone)cloth.Retime(now,next);
        deadline=next;
        cloths.Add(new Cloth(image,bounds,now,deadline));
        RenderAt(now); // show the new snapshot on its very first frame, not after another animation
        return true;
    }
    internal static CloseFrameStore LoadHoleFrames()=>new(Path.Combine(AppContext.BaseDirectory,"WebWallpaper","close-hole-frames.bin"));
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80000|0x20|0x08000000|0x80;return p;}}
    public void Begin(){Prime();StartMotion();}
    internal void StartMotion(){if(!clock.IsRunning){clock.Start();tick.Start();}}
    internal void Prime()
    {
        memory=CreateCompatibleDC(IntPtr.Zero);
        var info=new BitmapInfo{Header=new(){Size=40,Width=viewport.Width,Height=-viewport.Height,Planes=1,BitCount=32}};
        dib=CreateDIBSection(memory,ref info,0,out pixels,IntPtr.Zero,0);
        if(memory==IntPtr.Zero||dib==IntPtr.Zero||pixels==IntPtr.Zero)throw new InvalidOperationException("Layered surface unavailable");
        old=SelectObject(memory,dib);
        nativeFrame=new Bitmap(viewport.Width,viewport.Height,viewport.Width*4,PixelFormat.Format32bppPArgb,pixels);
        RenderInitial();Show();
    }
    unsafe void RenderInitial()
    {
        int w=viewport.Width,h=viewport.Height;
        new Span<uint>((void*)pixels,w*h).Clear();
        var source=cloths[0].Image;
        var src=source.LockBits(new Rectangle(Point.Empty,source.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try
        {
            int ox=window.Left-viewport.Left,oy=window.Top-viewport.Top;
            for(int y=0;y<source.Height;y++)
            {
                uint* input=(uint*)((byte*)src.Scan0+y*src.Stride);
                uint* output=(uint*)pixels+(oy+y)*w+ox;
                for(int x=0;x<source.Width;x++)output[x]=input[x]|0xff000000;
            }
        }
        finally{source.UnlockBits(src);}
        Present();
    }
    void Present()
    {
        var pos=viewport.Location;var size=viewport.Size;var zero=Point.Empty;var blend=new Blend{Alpha=255,Format=1};
        if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,memory,ref zero,0,ref blend,2))throw new InvalidOperationException("Layered update failed");
    }
    void Finish(){finished=true;tick.Stop();Hide();}
    static float Smooth(float a,float b,float x){float t=Math.Clamp((x-a)/(b-a),0,1);return t*t*(3-2*t);}
    void BuildMesh(Cloth cloth,float t)
    {
        var window=cloth.Bounds;var source=cloth.Image;
        float ox=(window.Left-viewport.Left)*scale,oy=(window.Top-viewport.Top)*scale;
        float maxDistance=MathF.Sqrt(window.Width*(float)window.Width+window.Height*(float)window.Height)*scale;
        float dirX=ox+window.Width*scale*.5f-sink.X,dirY=oy+window.Height*scale*.5f-sink.Y;
        float length=MathF.Sqrt(dirX*dirX+dirY*dirY);if(length<1){dirX=1;dirY=0;}else{dirX/=length;dirY/=length;}
        float perpX=-dirY,perpY=dirX;
        for(int y=0;y<=NY;y++)for(int x=0;x<=NX;x++)
        {
            float u=x/(float)NX,v=y/(float)NY;
            float dx=ox+u*window.Width*scale-sink.X,dy=oy+v*window.Height*scale-sink.Y;
            float distance=MathF.Sqrt(dx*dx+dy*dy),normalized=distance/Math.Max(1,maxDistance);
            float pull=Smooth(.025f+.16f*normalized,.84f+.12f*normalized,t);
            float collapse=1-pull;
            float fold=Smooth(.08f,.38f,t)*(1-Smooth(.76f,1,t));
            float longitudinal=dx*dirX+dy*dirY,transverse=dx*perpX+dy*perpY;
            // Cross-section gathers like fabric through a ring. Broad traveling
            // pleats are continuous, with a much smaller longitudinal ripple.
            float phase=transverse/maxDistance*5.1f+longitudinal/maxDistance*.7f-1.6f*t;
            float wave=MathF.Sin(phase*2*MathF.PI);
            float amplitude=Math.Min(24*scale,maxDistance*.020f)*fold*collapse;
            float along=longitudinal*collapse+wave*amplitude*.6f;
            float across=transverse*collapse*(1-.64f*pull)+wave*amplitude;
            float angle=.30f*pull;
            float cos=MathF.Cos(angle),sin=MathF.Sin(angle);
            float rx=along*dirX+across*perpX,ry=along*dirY+across*perpY;
            float px=sink.X+rx*cos-ry*sin,py=sink.Y+rx*sin+ry*cos;
            float light=1-fold*.12f+fold*.19f*MathF.Cos(phase*2*MathF.PI);
            mesh[x,y]=new(px,py,u*(source.Width-1),v*(source.Height-1),light);
        }
    }

    // Normalized entry point retained for the standalone render audit.
    void Render(double progress)=>RenderAt(progress*deadline);
    unsafe void RenderAt(double now)
    {
        var rect=new Rectangle(0,0,frame.Width,frame.Height);
        var dest=frame.LockBits(rect,ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
        try
        {
            for(int y=0;y<frame.Height;y++)new Span<byte>((byte*)dest.Scan0+y*dest.Stride,frame.Width*4).Clear();
            // Oldest first, newest on top; all pieces share the same sink and DIB.
            foreach(var cloth in cloths)
            {
                if(cloth.Gone)continue;
                float t=cloth.ProgressAt(now);cloth.LastProgress=t;
                if(!fragmented)BuildMesh(cloth,t);
                if((!fragmented&&InsideHorizon(t))||t>=.999f){cloth.Gone=true;continue;}
                if(t<=.00001f)continue; // new entrants are drawn at native resolution below
                var source=cloth.Image;
                var src=source.LockBits(new Rectangle(Point.Empty,source.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                try
                {
                    if(fragmented){DrawFragments(cloth,t,src,dest);}
                    else for(int y=NY-1;y>=0;y--)for(int x=0;x<NX;x++)
                    {
                        var a=mesh[x,y];var b=mesh[x+1,y];var c=mesh[x,y+1];var d=mesh[x+1,y+1];
                        Triangle(a,b,c,src,dest);
                        Triangle(b,d,c,src,dest);
                    }
                }
                finally{source.UnlockBits(src);}
            }
        }
        finally{frame.UnlockBits(dest);}
        bool reached=!absorbed&&cloths.All(c=>c.Gone);
        if(reached)completedAt=now;
        var bitmap=frame.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try
        {
            int w=viewport.Width,h=viewport.Height;
            if(frame.Width==w&&frame.Height==h)
            {
                for(int y=0;y<h;y++)Buffer.MemoryCopy((byte*)bitmap.Scan0+y*bitmap.Stride,(uint*)pixels+y*w,w*4,w*4);
            }
            else
            {
                int cachedA=-1,cachedB=-1;
                uint[] a=rowA,b=rowB;
                for(int y=0;y<h;y++)
                {
                    float sy=Math.Clamp((y+.5f)*frame.Height/h-.5f,0,frame.Height-1);
                    int iy=(int)sy,iy2=Math.Min(frame.Height-1,iy+1);uint wy=(uint)((sy-iy)*256);
                    if(cachedA!=iy)
                    {
                        if(cachedB==iy){(a,b)=(b,a);(cachedA,cachedB)=(cachedB,cachedA);}
                        else{Horizontal(bitmap,iy,a);cachedA=iy;}
                    }
                    if(cachedB!=iy2){Horizontal(bitmap,iy2,b);cachedB=iy2;}
                    uint* output=(uint*)pixels+y*w;
                    if(wy==0){fixed(uint* input=a)Buffer.MemoryCopy(input,output,w*4,w*4);}
                    else for(int x=0;x<w;x++)output[x]=Mix(a[x],b[x],wy);
                }
            }
        }
        finally{frame.UnlockBits(bitmap);}
        // Show the exact native-resolution snapshot on a joining window's first frame.
        // It is immediately visible at its original screen position, then bends into the mesh.
        if(nativeFrame!=null&&cloths.Any(c=>!c.Gone&&c.LastProgress<=.00001f))
        {
            using var g=Graphics.FromImage(nativeFrame);
            g.CompositingMode=CompositingMode.SourceCopy;
            foreach(var c in cloths)
                if(!c.Gone&&c.LastProgress<=.00001f)
                    g.DrawImageUnscaled(c.Image,c.Bounds.X-viewport.X,c.Bounds.Y-viewport.Y);
        }
        CompositeAtmosphere(now);
        Present();
        // Only the last absorbed piece triggers the single completion sound.
        if(reached){absorbed=true;Absorbed?.Invoke();}
    }
    // Independent textured tiles preserve the exact initial window, then detach,
    // spiral and shrink into the display midpoint instead of folding as cloth.
    unsafe void DrawFragments(Cloth cloth,float t,BitmapData source,BitmapData dest){
        const int cols=24,rows=14;
        float ox=(cloth.Bounds.Left-viewport.Left)*scale,oy=(cloth.Bounds.Top-viewport.Top)*scale;
        float w=cloth.Bounds.Width*scale,h=cloth.Bounds.Height*scale;
        for(int y=0;y<rows;y++)for(int x=0;x<cols;x++){
            float u0=x/(float)cols,u1=(x+1f)/cols,v0=y/(float)rows,v1=(y+1f)/rows;
            float cx=ox+(u0+u1)*w/2,cy=oy+(v0+v1)*h/2,dx=cx-sink.X,dy=cy-sink.Y;
            float radius=MathF.Sqrt(dx*dx+dy*dy),delay=.18f*((x*73+y*37)%23)/22f;
            float progress=Smooth(delay,.96f,t),shrink=1-progress;
            if(shrink<.008f)continue;
            float a=progress*(.8f+1.8f*(1-Math.Min(1,radius/Math.Max(w,h)))),cs=MathF.Cos(a),sn=MathF.Sin(a);
            float tremor=1.2f*scale*Smooth(.60f,.80f,t)*(1-Smooth(.90f,1,t));float tx=sink.X+(dx*cs-dy*sn)*shrink+MathF.Sin(t*61)*tremor,ty=sink.Y+(dx*sn+dy*cs)*shrink+MathF.Cos(t*57)*tremor*.6f;
            float separation=1-.20f*Smooth(0,.28f,progress);float halfW=w/(2*cols)*shrink*separation,halfH=h/(2*rows)*shrink*separation,angle=progress*((x*19+y*11)%9-4)*.29f;
            float co=MathF.Cos(angle),si=MathF.Sin(angle);
            Vertex V(float px,float py,float u,float v)=>new(tx+px*co-py*si,ty+px*si+py*co,u*(cloth.Image.Width-1),v*(cloth.Image.Height-1),1-progress*.22f);
            var q0=V(-halfW,-halfH,u0,v0);var q1=V(halfW,-halfH,u1,v0);var q2=V(-halfW,halfH,u0,v1);var q3=V(halfW,halfH,u1,v1);
            Triangle(q0,q1,q2,source,dest);Triangle(q1,q3,q2,source,dest);
        }
    }
    bool InsideHorizon(float t)
    {
        if(t<.50f)return false;
        float radius=scale*Math.Clamp(MathF.Sqrt(window.Width*(float)window.Height)*.31f,230,410)*.073f;
        float r2=radius*radius;
        for(int y=0;y<=NY;y++)for(int x=0;x<=NX;x++)
        {
            float dx=mesh[x,y].X-sink.X,dy=mesh[x,y].Y-sink.Y;
            if(dx*dx+dy*dy>r2)return false;
        }
        return true;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static uint Mix(uint a,uint b,uint w)
    {
        const uint mask=0x00ff00ff;uint z=256-w;
        uint rb=(((a&mask)*z+(b&mask)*w)>>8)&mask;
        uint ag=(((((a>>8)&mask)*z+((b>>8)&mask)*w)>>8)&mask)<<8;
        return rb|ag;
    }
    unsafe void Horizontal(BitmapData bitmap,int y,uint[] output)
    {
        uint* input=(uint*)((byte*)bitmap.Scan0+y*bitmap.Stride);
        int last=frame.Width-1;
        for(int x=0;x<output.Length;x++){int ix=xMap[x];output[x]=Mix(input[ix],input[Math.Min(last,ix+1)],xWeights[x]);}
    }
    void CompositeAtmosphere(double now)
    {
        if(nativeFrame==null)return;
        using var g=Graphics.FromImage(nativeFrame);
        g.CompositingMode=CompositingMode.SourceOver;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        float elapsed=(float)now;
        float t=(float)Math.Clamp(now/duration,0,1);
        float endFade=completedAt<0?1:1-Smooth(0,(float)TailTime,(float)(now-completedAt));
        float x=sink.X/scale,y=sink.Y/scale;
        float appear=Smooth(.015f,.16f,t)*endFade;
        float diameter=Math.Clamp(MathF.Sqrt(window.Width*(float)window.Height)*.31f,230,410)*(.76f+.24f*Smooth(0,.25f,t));
        // Never synthesize another black hole for a maximized window.
        // Only the existing wallpaper supplies the absorption target.
        if(fragmented)return;
        DrawWind(g,Math.Min(t,.80f),elapsed,x,y,diameter,endFade);
        // The high-detail hole is composited at actual screen resolution, after
        // the cloth is scaled. Never pass the hole through the reduced mesh.
        float mediaTime=elapsed%6f;
        int index=Math.Min(MediaFrames-1,(int)(mediaTime*24f));
        var state=g.Save();g.TranslateTransform(x,y);g.RotateTransform(-32);
        using var attrs=new ImageAttributes();attrs.SetWrapMode(WrapMode.TileFlipXY);
        attrs.SetColorMatrix(new ColorMatrix{Matrix33=appear});
        float q=diameter/MediaSize;
        var dest=Rectangle.Round(new RectangleF((CropX-MediaSize*.5f)*q,(CropY-MediaSize*.5f)*q,TileW*q,TileH*q));
        g.DrawImage(holeFrames.Get(index),dest,0,0,TileW,TileH,GraphicsUnit.Pixel,attrs);
        g.Restore(state);
    }
    void DrawWind(Graphics g,float t,float elapsed,float x,float y,float diameter,float endFade)
    {
        float envelope=Smooth(.035f,.23f,t)*endFade;
        if(envelope<.01f)return;
        float inner=diameter*.045f;
        PointF Position(WindSeed p,float u)
        {
            u=Math.Clamp(u,0,1);
            // Radial acceleration and increasing angular velocity: visible
            // streaks curve inward, rather than being emitted from the hole.
            float r=inner+(p.Radius-inner)*(1-MathF.Pow(u,1.75f));
            float a=p.Angle+p.Twist*.55f*MathF.Log(p.Radius/Math.Max(inner,r));
            return new PointF(x+MathF.Cos(a)*r,y+MathF.Sin(a)*r);
        }
        foreach(var p in wind)
        {
            float u=(p.Phase+(elapsed*.35f+t*2f)*p.Rate)%1f;
            float life=Smooth(0,.17f,u)*(1-Smooth(.9f,1,u));
            float alpha=envelope*life;
            if(alpha<.035f)continue;
            float span=.11f+.12f*u;
            var pts=new PointF[5];
            for(int i=0;i<pts.Length;i++)pts[i]=Position(p,u-span*(1-i/4f));
            // Feathered low-opacity halo and tapered gold-white core.
            for(int i=0;i<4;i++)
            {
                float taper=(i+1)/4f;
                int a=(int)(alpha*taper*56);
                using var glow=new Pen(Color.FromArgb((int)(alpha*taper*12),221,192,149),p.Width*4.5f){StartCap=LineCap.Round,EndCap=LineCap.Round};
                using var core=new Pen(Color.FromArgb(a,245,230,205),Math.Max(.6f,p.Width*(.45f+.55f*taper))){StartCap=LineCap.Round,EndCap=LineCap.Round};
                g.DrawLine(glow,pts[i],pts[i+1]);g.DrawLine(core,pts[i],pts[i+1]);
            }
        }
    }
    unsafe void Triangle(Vertex a,Vertex b,Vertex c,BitmapData src,BitmapData dst)
    {
        float x1=b.X-a.X,y1=b.Y-a.Y,x2=c.X-a.X,y2=c.Y-a.Y;
        float det=x1*y2-y1*x2;if(MathF.Abs(det)<.0001f)return;
        int left=Math.Max(0,(int)MathF.Floor(Math.Min(a.X,Math.Min(b.X,c.X))));
        int right=Math.Min(frame.Width-1,(int)MathF.Ceiling(Math.Max(a.X,Math.Max(b.X,c.X))));
        int top=Math.Max(0,(int)MathF.Floor(Math.Min(a.Y,Math.Min(b.Y,c.Y))));
        int bottom=Math.Min(frame.Height-1,(int)MathF.Ceiling(Math.Max(a.Y,Math.Max(b.Y,c.Y))));
        float inv=1/det,db=y2*inv,dc=-y1*inv;
        float du=(b.U-a.U)*db+(c.U-a.U)*dc,dv=(b.V-a.V)*db+(c.V-a.V)*dc,dl=(b.Light-a.Light)*db+(c.Light-a.Light)*dc;
        int sw=src.Width,sh=src.Height;
        for(int y=top;y<=bottom;y++)
        {
            float yy=y+.5f-a.Y,xx=left+.5f-a.X;
            float w1=(xx*y2-yy*x2)*inv,w2=(x1*yy-y1*xx)*inv;
            float w0=1-w1-w2;
            float lo=0,hi=right-left;
            if(!Clip(w0,-db-dc,ref lo,ref hi)||!Clip(w1,db,ref lo,ref hi)||!Clip(w2,dc,ref lo,ref hi))continue;
            int start=(int)MathF.Ceiling(lo),end=(int)MathF.Floor(hi);
            float u=a.U*w0+b.U*w1+c.U*w2+start*du+.5f,v=a.V*w0+b.V*w1+c.V*w2+start*dv+.5f,light=a.Light*w0+b.Light*w1+c.Light*w2+start*dl;
            uint* output=(uint*)((byte*)dst.Scan0+y*dst.Stride)+left;
            for(int x=start;x<=end;x++,u+=du,v+=dv,light+=dl)
            {
                int sx=Math.Clamp((int)u,0,sw-1),sy=Math.Clamp((int)v,0,sh-1);
                uint p=((uint*)((byte*)src.Scan0+sy*src.Stride))[sx];
                uint r=(uint)Math.Min(255,((p>>16)&255)*light),green=(uint)Math.Min(255,((p>>8)&255)*light),blue=(uint)Math.Min(255,(p&255)*light);
                output[x]=0xff000000|(r<<16)|(green<<8)|blue;
            }
        }

    }
    static bool Clip(float w,float delta,ref float lo,ref float hi)
    {
        if(MathF.Abs(delta)<1e-8f)return w>=-.0001f;
        float edge=(-.0001f-w)/delta;
        if(delta>0)lo=Math.Max(lo,edge);else hi=Math.Min(hi,edge);
        return lo<=hi;
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){tick.Dispose();nativeFrame?.Dispose();foreach(var cloth in cloths)cloth.Image.Dispose();cloths.Clear();frame.Dispose();if(ownHoleFrames)holeFrames.Dispose();}
        if(memory!=IntPtr.Zero){if(old!=IntPtr.Zero)SelectObject(memory,old);if(dib!=IntPtr.Zero)DeleteObject(dib);DeleteDC(memory);memory=dib=IntPtr.Zero;}
        base.Dispose(disposing);
    }
    [StructLayout(LayoutKind.Sequential)]struct BitmapHeader{public uint Size;public int Width,Height;public ushort Planes,BitCount;public uint Compression,SizeImage;public int XPels,YPels;public uint ClrUsed,ClrImportant;}
    [StructLayout(LayoutKind.Sequential)]struct BitmapInfo{public BitmapHeader Header;public uint Colors;}
    [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend{public byte Op,Flags,Alpha,Format;}
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dc,ref Point pos,ref Size size,IntPtr src,ref Point zero,uint key,ref Blend blend,uint flags);
}
