using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed class WindowCloseAnimation : IDisposable
{
    readonly Func<bool> allowed;
    readonly Func<int> speed,devourSpeed,absorptionSpeed;
    readonly Func<Rectangle,bool> centralHoleVisible;
    readonly Action<string> log;
    readonly WindowCloseAudio audio;
    readonly Hook mouseHook, keyHook;
    readonly System.Windows.Forms.Timer timer = new(){Interval=16};
    IntPtr mouse, keyboard;
    internal const int MaxWaiting=6;
    internal const long MaxWaitingBytes=128L*1024*1024, MaxQueueAge=250;
    readonly List<Capture> pending=new();
    ClothOverlay? overlay,primed; Capture? primedCapture;long primeUntil; Bitmap[]? holeFrames;
    bool disposed, enabled, suspended;
    long waitingBytes;
    int windowCaptureInFlight;
    sealed record Capture(IntPtr Window,uint Process,uint Thread,Rectangle Bounds,Point Anchor,Bitmap Image,long Expires)
    {
        internal long ConfirmedAt=-1;internal bool Maximized;
        internal long Bytes=>(long)Bounds.Width*Bounds.Height*4;
    }
    public WindowCloseAnimation(Func<bool> allowed, Func<int> speed, Action<string> log, Func<int>? devourSpeed=null, Func<Rectangle,bool>? centralHoleVisible=null, Func<int>? absorptionSpeed=null)
    {
        this.allowed=allowed; this.speed=speed; this.log=log;this.devourSpeed=devourSpeed??speed;this.centralHoleVisible=centralHoleVisible??(_=>false);this.absorptionSpeed=absorptionSpeed??(()=>100);
        var context=SynchronizationContext.Current;
        audio=new WindowCloseAudio(message=>{if(context!=null)context.Post(_=>{if(!disposed)log(message);},null);else if(!disposed)log(message);});
        mouseHook=Mouse; keyHook=Keyboard;
        timer.Tick+=(_,_)=>Tick();
    }
    public void ConfigureAudio(bool on,int level)=>audio.Configure(on,level);
    public bool SetEnabled(bool value)=>SetEnabled(value,null);
    internal bool SetEnabled(bool value,Bitmap[]? prepared)
    {
        if(disposed||enabled==value||!value){
            if(prepared!=null)foreach(var f in prepared)f.Dispose();
            if(disposed)return false;
            if(enabled==value)return enabled;
            enabled=false;Stop();return false;
        }
        enabled=true;
        try{holeFrames=prepared??ClothOverlay.LoadHoleFrames();}
        catch(Exception ex){enabled=false;log("Window absorption disabled: "+ex.Message);return false;}
        var module=GetModuleHandle(null);
        mouse=SetWindowsHookEx(14,mouseHook,module,0);
        keyboard=SetWindowsHookEx(13,keyHook,module,0);
        if(mouse==IntPtr.Zero || keyboard==IntPtr.Zero)
        {Stop();enabled=false;log("Window absorption: input monitoring unavailable; normal closing retained.");}
        else timer.Start();
        return enabled;
    }
    void Stop()
    {
        timer.Stop();audio.Stop();
        if(mouse!=IntPtr.Zero)UnhookWindowsHookEx(mouse);
        if(keyboard!=IntPtr.Zero)UnhookWindowsHookEx(keyboard);
        mouse=keyboard=IntPtr.Zero;Clear();suspended=false;
        overlay?.Dispose();overlay=null;if(holeFrames!=null){foreach(var f in holeFrames)f.Dispose();holeFrames=null;}
    }
    void Clear()
    {
        foreach(var capture in pending)capture.Image.Dispose();
        pending.Clear();waitingBytes=0;CancelPrime();
    }
    Capture RemoveAt(int i,bool dispose)
    {
        var capture=pending[i];pending.RemoveAt(i);waitingBytes-=capture.Bytes;
        if(dispose)capture.Image.Dispose();
        return capture;
    }
    // Poll every candidate even while another overlay or its completion cue is active.
    // A pending head preserves gesture order; cancelled/expired entries never animate.
    void ObservePending()
    {
        long now=Environment.TickCount64;
        for(int i=0;i<pending.Count;)
        {
            var c=pending[i];
            if(c.ConfirmedAt>=0)
            {
                if(now-c.ConfirmedAt>MaxQueueAge){RemoveAt(i,true);continue;}
                i++;continue;
            }
            if(now>=c.Expires){RemoveAt(i,true);continue;}
            if(!IsWindow(c.Window)){c.ConfirmedAt=now;i++;continue;}
            uint thread=GetWindowThreadProcessId(c.Window,out uint pid);
            if(thread!=c.Thread||pid!=c.Process||IsIconic(c.Window)){RemoveAt(i,true);continue;}
            if(!IsWindowVisible(c.Window))c.ConfirmedAt=now;
            i++;
        }
    }
    bool Ready => enabled && allowed();
    IntPtr Mouse(int n,IntPtr msg,IntPtr data)
    {
        try
        {
            if(n>=0 && Ready && (msg.ToInt64()==0x201 || msg.ToInt64()==0x202))
            {
                var pt=Marshal.PtrToStructure<MouseInfo>(data);
                // Accessibility and desktop automation clicks follow the same confirmed-close safeguards.
                if((pt.Flags&2)==0)
                {
                    var h=GetAncestor(WindowFromPoint(pt.Point),2);
                    var foreground=GetForegroundWindow();
                    // A click-through layered overlay may be reported by WindowFromPoint.
                    // Only use the underlying foreground target for our own overlay.
                    if((overlay!=null&&overlay.IsHandleCreated&&h==overlay.Handle)||(primed!=null&&primed.IsHandleCreated&&h==primed.Handle))h=foreground;
                    if(h!=IntPtr.Zero && h==foreground)
                    {
                        GetWindowThreadProcessId(h,out uint owner);
                        if(owner!=Environment.ProcessId && IsCloseButton(h,pt.Point)){
                            Prepare(h,pt.Point,1500);
                            if(msg.ToInt64()==0x202)PrimeHandoff(h);
                        }
                    }
                }
            }
        }catch{}
        return CallNextHookEx(IntPtr.Zero,n,msg,data);
    }
    IntPtr Keyboard(int n,IntPtr msg,IntPtr data)
    {
        try
        {
            if(n>=0 && Ready && (msg.ToInt64()==0x100 || msg.ToInt64()==0x104))
            {
                var k=Marshal.PtrToStructure<KeyInfo>(data);
                if((k.Flags&16)==0)
                {
                    bool alt=(k.Flags&32)!=0, ctrl=(GetAsyncKeyState(0x11)&0x8000)!=0;
                    if((alt && k.Key==0x73) || (ctrl && (k.Key==0x57 || k.Key==0x73)) || (alt && k.Key==0x20))
                        Prepare(GetForegroundWindow(),null,alt&&k.Key==0x20?3500:1600);
                }
            }
        }catch{}
        return CallNextHookEx(IntPtr.Zero,n,msg,data);
    }
    static bool IsCloseButton(IntPtr h,Point p)
    {
        var lp=(IntPtr)((p.X&0xffff)|((p.Y&0xffff)<<16));
        if(SendMessageTimeout(h,0x84,IntPtr.Zero,lp,2,25,out var result)!=IntPtr.Zero && result.ToInt64()==20)return true;
        // Custom title bars sometimes expose HTCLIENT rather than HTCLOSE.
        // Only speculate inside the close-button zone; the real close must still occur.
        var b=WindowBounds(h);int dpi=(int)GetDpiForWindow(h);int zone=Math.Clamp(56*Math.Max(96,dpi)/96,56,140);
        return !b.IsEmpty&&p.X>=b.Right-zone&&p.X<b.Right&&p.Y>=b.Top&&p.Y<b.Top+zone;
    }
    static Rectangle WindowBounds(IntPtr h)
    {
        if(DwmGetWindowAttribute(h,9,out var r,16)!=0 && !GetWindowRect(h,out r))return Rectangle.Empty;
        return Rectangle.FromLTRB(r.L,r.T,r.R,r.B);
    }
    static Point CloseAnchor(IntPtr h,Rectangle b,Point? clicked)
    {
        if(clicked is Point c)return c;
        if(GetWindowRect(h,out var wr) && DwmGetWindowAttribute(h,5,out var buttons,16)==0 && buttons.R>buttons.L)
        {
            int buttonWidth=Math.Clamp((buttons.R-buttons.L)/3,20,100);
            return new(wr.L+buttons.R-buttonWidth/2,wr.T+(buttons.T+buttons.B)/2);
        }
        return new(b.Right-Math.Min(24,b.Width/3),b.Top+Math.Min(16,b.Height/3));
    }
    // Standard maximization plus borderless/custom title bars covering the work area.
    internal static bool IsMaximizedLike(bool zoomed,Rectangle bounds,Rectangle work){
        // A restored window can be almost full-screen: only the Windows
        // maximized state selects the wallpaper Devour path.
        return zoomed;
    }
    int SelectedSpeed(Capture c)=>c.Maximized?devourSpeed():speed();
    void Prepare(IntPtr h,Point? clicked,int timeout)
    {
        if(h==IntPtr.Zero || h==GetShellWindow() || h==GetDesktopWindow() || !IsWindowVisible(h) || IsIconic(h))return;
        uint thread=GetWindowThreadProcessId(h,out uint pid);
        if(pid==Environment.ProcessId||thread==0||pid==0)return;
        if(GetWindowDisplayAffinity(h,out uint affinity) && affinity!=0)return;
        ObservePending();
        if(pending.Any(c=>c.ConfirmedAt<0&&c.Window==h&&c.Process==pid&&c.Thread==thread))return;
        if(pending.Count>=MaxWaiting||(overlay?.RetainedClothCount??0)+pending.Count>=MaxWaiting+1)return;
        Rectangle original=WindowBounds(h);
        Rectangle bounds=Rectangle.Intersect(original,Screen.FromHandle(h).Bounds);
        if(bounds.Width<100 || bounds.Height<70 || (long)bounds.Width*bounds.Height>18000000)return;
        Point anchor=CloseAnchor(h,original,clicked);
        if(!bounds.Contains(anchor)||(long)bounds.Width*bounds.Height*4>MaxWaitingBytes-waitingBytes-(overlay?.RetainedBytes??0))return;
        Bitmap? bmp=null;
        try
        {
            bool obscured=overlay!=null&&overlay.Bounds.IntersectsWith(bounds);
            bool foreground=GetForegroundWindow()==h;
            var cls=new System.Text.StringBuilder(96);
            GetClassName(h,cls,cls.Capacity);
            bool explorer=cls.ToString() is "CabinetWClass" or "ExploreWClass";
            // Explorer can render its exact contents even behind the active layered surface.
            // Use the target capture for every Explorer, occluded, or nonforeground window.
            if(explorer||obscured||!foreground)bmp=CaptureWindowBehindOverlay(h,pid,thread,bounds);
            if(bmp==null)
            {
                if(obscured||!foreground)return; // never substitute another app's pixels
                bmp=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppRgb);
                using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size,CopyPixelOperation.SourceCopy);
            }
            var capture=new Capture(h,pid,thread,bounds,anchor,bmp,Environment.TickCount64+timeout){Maximized=IsMaximizedLike(IsZoomed(h),bounds,Screen.FromHandle(h).WorkingArea)};
            pending.Add(capture);waitingBytes+=capture.Bytes;bmp=null;
        }finally{bmp?.Dispose();}
    }
    Bitmap? CaptureWindowBehindOverlay(IntPtr h,uint pid,uint thread,Rectangle bounds)
    {
        if(Interlocked.CompareExchange(ref windowCaptureInFlight,1,0)!=0)return null;
        Task<Bitmap?> task;
        try
        {
            task=Task.Run(()=>
            {
                try
                {
                    if(GetWindowThreadProcessId(h,out uint current)!=thread||current!=pid||
                        !GetWindowRect(h,out var wr))return null;
                    var rawBounds=Rectangle.FromLTRB(wr.L,wr.T,wr.R,wr.B);
                    if(!rawBounds.Contains(bounds)||rawBounds.Width<=0||rawBounds.Height<=0||
                        (long)rawBounds.Width*rawBounds.Height>18000000)return null;
                    using var raw=new Bitmap(rawBounds.Width,rawBounds.Height,PixelFormat.Format32bppRgb);
                    using(var g=Graphics.FromImage(raw))
                    {
                        var dc=g.GetHdc();
                        try{if(!PrintWindow(h,dc,2))return null;}
                        finally{g.ReleaseHdc(dc);}
                    }
                    if(GetWindowThreadProcessId(h,out current)!=thread||current!=pid)return null;
                    var crop=new Rectangle(bounds.X-rawBounds.X,bounds.Y-rawBounds.Y,bounds.Width,bounds.Height);
                    return raw.Clone(crop,PixelFormat.Format32bppRgb);
                }
                catch{return null;}
                finally{Interlocked.Exchange(ref windowCaptureInFlight,0);}
            });
        }
        catch{Interlocked.Exchange(ref windowCaptureInFlight,0);return null;}
        // A hung foreign window must never hold a system-wide input hook.
        // Only one native capture may be outstanding; a late bitmap is disposed.
        if(task.Wait(80))return task.Result;
        _=task.ContinueWith(t=>{if(t.Status==TaskStatus.RanToCompletion)t.Result?.Dispose();},
            CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        return null;
    }
    // On a close-button release, hold an exact click-through snapshot over the
    // closing window before Windows paints the uncovered desktop. Never intercept
    // or suppress the actual close, and remove the hold immediately on a veto.
    void PrimeHandoff(IntPtr hwnd){
        if(overlay!=null||primed!=null||holeFrames==null)return;
        var c=pending.FirstOrDefault(x=>x.Window==hwnd&&x.ConfirmedAt<0);if(c==null)return;
        try{
            var clone=c.Image.Clone(new Rectangle(Point.Empty,c.Image.Size),PixelFormat.Format32bppRgb);
            primed=new ClothOverlay(clone,c.Bounds,c.Anchor,SelectedSpeed(c),holeFrames,c.Maximized,centralHoleVisible);
            primed.Prime();primedCapture=c;primeUntil=Environment.TickCount64+100;
        }catch{CancelPrime();}
    }
    void CancelPrime(){primed?.Dispose();primed=null;primedCapture=null;}
    void Tick()
    {
        if(!enabled || !allowed())
        {
            if(!suspended){suspended=true;Clear();audio.Stop();overlay?.Dispose();overlay=null;}
            return;
        }
        suspended=false;
        ObservePending();
        if(primed!=null&&(primedCapture==null||!pending.Contains(primedCapture)||primedCapture.ConfirmedAt<0&&Environment.TickCount64>=primeUntil))CancelPrime();
        if(overlay?.Finished==true)
        {
            if(!overlay.ClothAbsorbed)audio.Stop();
            overlay.Dispose();overlay=null;
        }
        // No delayed animation queue. Every confirmed window is admitted on this tick.
        // A vetoed close does not block an unrelated successful close.
        for(int i=0;i<pending.Count;)
        {
            if(pending[i].ConfirmedAt<0){i++;continue;}
            var capture=RemoveAt(i,false);
            try
            {
                if(overlay!=null&&!overlay.ClothAbsorbed)
                {
                    if(!capture.Maximized&&overlay.TryAdd(capture.Image,capture.Bounds))
                    {
                        audio.Extend(overlay.SessionDeadline);
                        continue;
                    }
                    // A different monitor, capture cap, or expired session fails open.
                    capture.Image.Dispose();continue;
                }
                // Once the prior cloth group is gone, a new close starts immediately.
                // The audio worker cancels and drains any old completion cue first.
                if(overlay!=null){overlay.Dispose();overlay=null;}
                int selectedSpeed=SelectedSpeed(capture);
                if(primed!=null&&ReferenceEquals(primedCapture,capture)){
                    overlay=primed;primed=null;primedCapture=null;capture.Image.Dispose();overlay.Absorbed+=audio.Complete;overlay.StartMotion();
                }else{
                    CancelPrime();overlay=new ClothOverlay(capture.Image,capture.Bounds,capture.Anchor,selectedSpeed,holeFrames,capture.Maximized,centralHoleVisible);
                    overlay.Absorbed+=audio.Complete;overlay.Begin();
                }
                var monitor=Screen.FromPoint(capture.Anchor).Bounds;
                double pan=0;
                log("Window close animation: "+(capture.Maximized?"centered Devour fragments":"corner cloth")+" | "+selectedSpeed+"% | "+overlay.SessionDeadline.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+"s | "+capture.Bounds.Width+"x"+capture.Bounds.Height);
                audio.Play(overlay.SessionDeadline,pan,absorptionSpeed());
            }
            catch(Exception ex)
            {
                audio.Stop();if(overlay!=null)overlay.Dispose();overlay=null;
                // Bitmap.Dispose is idempotent; ownership may have transferred before rendering failed.
                capture.Image.Dispose();
                log("Window absorption skipped: "+ex.Message);
            }
        }
    }
    public void Dispose(){if(disposed)return;disposed=true;Stop();audio.Dispose();timer.Dispose();}
    [StructLayout(LayoutKind.Sequential)] struct Rect{public int L,T,R,B;}
    [StructLayout(LayoutKind.Sequential)] struct MouseInfo{public Point Point;public uint Data,Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)] struct KeyInfo{public uint Key,Scan,Flags,Time;public UIntPtr Extra;}
    delegate IntPtr Hook(int code,IntPtr w,IntPtr l);
    [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetWindowsHookEx(int id,Hook fn,IntPtr module,uint thread);
    [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr w,IntPtr l);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string? module);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")]static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int maxCount);
    [DllImport("user32.dll")]static extern bool GetWindowDisplayAffinity(IntPtr h,out uint affinity);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Rect r,int size);
    [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
}

internal sealed class ClothOverlay : Form
{
    const int NX=38, NY=28, MediaSize=768, TileW=656, TileH=288, CropX=56, CropY=240, MediaFrames=144;
    readonly Rectangle viewport, window;readonly bool fragmented;readonly Func<Rectangle,bool> centralHoleVisible;
    readonly PointF sink;
    readonly Bitmap frame; Bitmap? nativeFrame; readonly Bitmap[] holeFrames; readonly bool ownHoleFrames; readonly float scale; readonly int[] xMap; readonly uint[] xWeights, rowA, rowB;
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
    public ClothOverlay(Bitmap image,Rectangle bounds,Point anchor,int speed,Bitmap[]? sharedFrames=null,bool fragmented=false,Func<Rectangle,bool>? centralHoleVisible=null)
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
    internal static unsafe Bitmap[] LoadHoleFrames()
    {
        using var atlas=new Bitmap(Path.Combine(AppContext.BaseDirectory,"WebWallpaper","close-hole-atlas.png"));
        if(atlas.Width!=8*TileW||atlas.Height!=18*TileH)throw new InvalidDataException("Window close media has unexpected dimensions.");
        var frames=new Bitmap[MediaFrames];
        // Decode once, then copy premultiplied rows into compact frame tiles.
        var data=atlas.LockBits(new Rectangle(0,0,atlas.Width,atlas.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try
        {
            for(int i=0;i<frames.Length;i++)
            {
                var f=frames[i]=new Bitmap(TileW,TileH,PixelFormat.Format32bppPArgb);
                var dst=f.LockBits(new Rectangle(0,0,TileW,TileH),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
                try{for(int y=0;y<TileH;y++)Buffer.MemoryCopy((byte*)data.Scan0+((i/8)*TileH+y)*data.Stride+(i%8)*TileW*4,(byte*)dst.Scan0+y*dst.Stride,TileW*4,TileW*4);}
                finally{f.UnlockBits(dst);}
            }
            return frames;
        }
        catch{foreach(var f in frames)f?.Dispose();throw;}
        finally{atlas.UnlockBits(data);}
    }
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
        g.DrawImage(holeFrames[index],dest,0,0,TileW,TileH,GraphicsUnit.Pixel,attrs);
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
        if(disposing){tick.Dispose();nativeFrame?.Dispose();foreach(var cloth in cloths)cloth.Image.Dispose();cloths.Clear();frame.Dispose();if(ownHoleFrames)foreach(var f in holeFrames)f?.Dispose();}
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
