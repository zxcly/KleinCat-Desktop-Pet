using System.Diagnostics;
using System.Drawing.Imaging;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;

namespace KleinPet;

internal sealed partial class PetForm
{
    private readonly System.Windows.Forms.Timer single = new() { Interval=SystemInformation.DoubleClickTime };
    private Point pressPoint;
    private bool secondPress, mirrorThinking;
    private double typingUntil, nextSweep, nextDueCheck, lastClick=-1;
    private Bitmap? deskSprites;
    private DeskTools? toolsWindow;
    private readonly Notebook notebook = new();
    private readonly ToolStripMenuItem follow = new("键盘跟打"), shortcuts = new("全局快捷键");
    private readonly ToolStripMenuItem findFiles = new("快搜文件"), viewTasks = new("待办清单");
    private readonly List<(ToolStripMenuItem Item, int Volume)> levels = new();
    private MemoryStream? keyStream;
    private SoundPlayer? player;
    private bool listeningKeys, registeredFind, registeredTasks, attached, alternate;

    private void SetupDesk()
    {
        single.Tick += (_,_)=>{
            single.Stop();
            if (!dragging && !Sleeping && !beforeRest.HasValue) { Pinch(); SaveSettings(); }
        };
        settings.ClickVolume=Math.Clamp(settings.ClickVolume,0,100);
        var old=menu.Items.Cast<ToolStripItem>().ToArray();
        var exit=old.First(x=>x.Text=="退出小猫");
        var talk=old.First(x=>x.Text=="和克喵聊天（AI）");
        menu.Items.Clear();
        var stories=new ToolStripMenuItem("听克莱恩聊聊");
        for(int i=0;i<KleinVoice.Stories.Length;i++)
        {
            int index=i;
            stories.DropDownItems.Add(KleinVoice.Stories[index].Topic,null,(_,_)=>TellStory(index));
        }
        var play=new ToolStripMenuItem("陪伴与互动");
        var wallet=new ToolStripMenuItem("金镑与账本");
        var prefs=new ToolStripMenuItem("外观、提醒与设置");
        var keys=new ToolStripMenuItem("跟打与机械键音");
        follow.Click+=(_,_)=>{settings.KeyCompanion=!settings.KeyCompanion; SyncKeys(); SaveSettings();};
        keys.DropDownItems.Add(follow);
        keys.DropDownItems.Add(new ToolStripSeparator());
        foreach(var level in new[] { ("静音",0), ("轻声",18), ("适中",40), ("清脆",70) })
        {
            var item=new ToolStripMenuItem(level.Item1);
            levels.Add((item,level.Item2));
            item.Click+=(_,_)=>{
                settings.ClickVolume=level.Item2;
                if(level.Item2>0)settings.KeyCompanion=true;
                SyncKeys(); SaveSettings();
                if(settings.ClickVolume>0)PlayKey();
            };
            keys.DropDownItems.Add(item);
        }
        keys.DropDownItems.Add(new ToolStripSeparator());
        keys.DropDownItems.Add(new ToolStripMenuItem("只响应键盘活动，不读取输入内容"){Enabled=false});
        shortcuts.Click+=(_,_)=>{settings.Shortcuts=!settings.Shortcuts; SyncShortcuts(); SaveSettings();};
        prefs.DropDownItems.Add(shortcuts);
        prefs.DropDownItems.Add(new ToolStripSeparator());
        findFiles.Click+=(_,_)=>OpenTools(false);
        viewTasks.Click+=(_,_)=>OpenTools(true);
        menu.Items.Add(stories);
        menu.Items.Add(talk);
        if(File.Exists(Program.Arodes)) menu.Items.Add("打开阿罗德斯",null,(_,_)=>{
            try { Process.Start(new ProcessStartInfo(Program.Arodes) {UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(Program.Arodes)!}); }
            catch(Exception ex) { MessageBox.Show("暂时无法打开阿罗德斯。\n"+ex.Message,"克喵"); }
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(findFiles);
        menu.Items.Add(viewTasks);
        menu.Items.Add(keys);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(feedingMenu);
        menu.Items.Add(play);
        menu.Items.Add(wallet);
        foreach(var item in old)
        {
            if(item==exit || item==talk || item==feedingMenu || item==sleepMenu) continue;
            if(item is ToolStripSeparator){item.Dispose();continue;}
            string label=item.Text??"";
            if(item==wanderMenu || label.Contains("提醒") || label.StartsWith("偶尔") || label.Contains("大小")
                || label.StartsWith("重新") || label.Contains("屏幕") || label.Contains("睡姿") || label=="使用说明")
                prefs.DropDownItems.Add(item);
            else if(label.StartsWith("AI 模型")) menu.Items.Add(item);
            else if(label.Contains("金币")||label.Contains("金镑")||label.Contains("金库")||label.Contains("经费")||label.Contains("打劫"))
                wallet.DropDownItems.Add(item);
            else play.DropDownItems.Add(item);
        }
        menu.Items.Add(prefs);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(sleepMenu);
        menu.Items.Add(exit);
        menu.Opening+=(_,_)=>RefreshDeskMenu();
        RefreshDeskMenu();
    }
    private void RefreshDeskMenu()
    {
        follow.Checked=settings.KeyCompanion;
        follow.Text=settings.KeyCompanion && attached && !listeningKeys ? "键盘跟打（未能启用）" : "键盘跟打";
        shortcuts.Checked=settings.Shortcuts;
        foreach(var level in levels)level.Item.Checked=level.Volume==settings.ClickVolume;
        findFiles.ShortcutKeyDisplayString=registeredFind?"Ctrl+Alt+F":settings.Shortcuts&&attached?"快捷键不可用":"";
        viewTasks.ShortcutKeyDisplayString=registeredTasks?"Ctrl+Alt+T":settings.Shortcuts&&attached?"快捷键不可用":"";
        int count=notebook.Items.Count(t=>!t.Done);
        viewTasks.Text=count>0?$"待办清单  ·  {count}":"待办清单";
    }
    private void TellStory(int index)
    {
        if(beforeRest.HasValue)EndEyeBreak(false);
        reactions.Clear();single.Stop();
        lastPetContact=clock.Elapsed.TotalSeconds;
        React(KleinVoice.Stories[index].Clip,KleinVoice.Story(index),9);
    }
    private void OpenTools(bool showTasks)
    {
        if(toolsWindow==null || toolsWindow.IsDisposed)
        {
            toolsWindow=new DeskTools(notebook);
            toolsWindow.FormClosed+=(_,_)=>toolsWindow=null;
        }
        toolsWindow.OpenTab(showTasks);
    }

    private static bool IsNear(Point a,Point b) =>
        Math.Abs(a.X-b.X)<=Math.Max(4,SystemInformation.DoubleClickSize.Width) &&
        Math.Abs(a.Y-b.Y)<=Math.Max(4,SystemInformation.DoubleClickSize.Height);
    private void QueueClick(Action openChat)
    {
        single.Stop();
        if(secondPress){ secondPress=false; pinchTimes.Clear(); openChat(); return; }
        pressPoint=Cursor.Position;
        single.Start();
    }
    private void PickDeskSprite(double now,ref Bitmap picture,ref Rectangle source,ref double bob,ref float rotation)
    {
        picture=deskSprites??=new Bitmap(Path.Combine(AppContext.BaseDirectory,"typing-cat.png"));
        source=new Rectangle((int)(now*9)%2==0?15:606,15,590,548);
        bob=-Math.Abs(Math.Sin(now*28))*2.4;
        rotation=(float)Math.Sin(now*19)*.7f;
    }
    private void DrawMagic(Graphics g,double now)
    {
        const float k=.45f;
        using var glow=new SolidBrush(Color.FromArgb((int)(230*k),255,207,104));
        using var rim=new Pen(Color.FromArgb((int)(165*k),116,78,36),.9f);
        for(int i=0;i<4;i++)
        {
            float x=160+(i%2==0?-1:1)*(80+i*6);
            float y=290-(float)((now*65+i*15)%46);
            float r=(float)(4+Math.Sin(i+now*8)*2+k*3);
            PointF[] star=[new(x,y-r*1.3f),new(x+r*.27f,y-r*.25f),new(x+r,y),new(x+r*.27f,y+r*.25f),
                new(x,y+r*1.3f),new(x-r*.27f,y+r*.25f),new(x-r,y),new(x-r*.27f,y-r*.25f)];
            g.FillPolygon(glow,star);g.DrawPolygon(rim,star);
        }
    }
    private void DeskTick(double now)
    {
        if ((aiState=="offline" && now-aiStarted>8) || (aiState=="thinking" && now-aiStarted>245)) aiState=null;
        int tick=dragging || now<typingUntil || now-landedAt<.7 ? 33 :
            now<actionUntil || walkTarget.HasValue || now<blinkUntil || aiState!=null ? 50 : Sleeping ? 135 : 80;
        if(timer.Interval!=tick) timer.Interval=tick;
        if(now>=nextSweep)
        {
            nextSweep=now+5;
            var hot=clips.Where(x=>x.Key!="idle" && x.Value.Loaded).OrderByDescending(x=>x.Value.Used).ToArray();
            for(int i=0;i<hot.Length;i++)
                if(i>=9 || Environment.TickCount64-hot[i].Value.Used>20000)hot[i].Value.Dispose();
        }
        if(now>=nextDueCheck && !dragging && !beforeRest.HasValue && !settings.Sleep && !menu.Visible && now>actionUntil && aiState==null)
        {
            nextDueCheck=now+2;
            var item=notebook.Items.FirstOrDefault(t=>!t.Done&&!t.Notified&&t.Due<=DateTime.Now);
            if(item!=null)
            {
                string title=item.Title;
                if(title.Length>26)title=string.Concat(title.EnumerateRunes().Take(25))+"…";
                React("letter","你托我记的事，到时间了。\n"+title,12);
                notebook.MarkNotified(item);
                toolsWindow?.RefreshTasks();
            }
        }
    }

    // WM_INPUT is used only as an activity pulse. No input payload is read.
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardDevice { public ushort Page,Usage; public uint Flags; public IntPtr Target; }
    [DllImport("user32.dll")] private static extern bool RegisterRawInputDevices([In] KeyboardDevice[] devices,uint count,uint size);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr handle,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr handle,int id);
    private bool Listen(bool on)
    {
        var device=new KeyboardDevice { Page=1,Usage=6,Flags=on?0x100u:1u,Target=on?Handle:IntPtr.Zero };
        return RegisterRawInputDevices(new[]{device},1,(uint)Marshal.SizeOf<KeyboardDevice>());
    }
    private void AttachDesk() {attached=true;SyncKeys();SyncShortcuts();}
    private void SyncKeys()
    {
        if(!attached)return;
        if(listeningKeys && !settings.KeyCompanion){Listen(false);listeningKeys=false;typingUntil=0;}
        if(!listeningKeys && settings.KeyCompanion)listeningKeys=Listen(true);
        player?.Dispose();keyStream?.Dispose();player=null;keyStream=null;
        if(listeningKeys && settings.ClickVolume>0)
        {
            keyStream=new MemoryStream(KeySound(settings.ClickVolume));
            player=new SoundPlayer(keyStream);
        }
        RefreshDeskMenu();
    }
    private void SyncShortcuts()
    {
        if(!attached)return;
        if(registeredFind)UnregisterHotKey(Handle,7001);
        if(registeredTasks)UnregisterHotKey(Handle,7002);
        registeredFind=settings.Shortcuts&&RegisterHotKey(Handle,7001,0x4003,0x46);
        registeredTasks=settings.Shortcuts&&RegisterHotKey(Handle,7002,0x4003,0x54);
        RefreshDeskMenu();
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0xFF && listeningKeys && settings.KeyCompanion && !settings.Sleep && !dragging && !beforeRest.HasValue)
            TypingPulse(clock.Elapsed.TotalSeconds);
        if(m.Msg==0x312 && (m.WParam.ToInt32()==7001 || m.WParam.ToInt32()==7002))
        {
            OpenTools(m.WParam.ToInt32()==7002);
            return;
        }
        base.WndProc(ref m);
    }
    private void TypingPulse(double now)
    {
        if(now>typingUntil)alternate=false;
        Touch();walkTarget=null;returnToNap=false;
        typingUntil=now+.46; nextWalk=now+8;
        alternate=!alternate;
        if((alternate || now-lastClick>.21) && now-lastClick>.039){lastClick=now;PlayKey();}
    }
    private void PlayKey()
    {
        if(player==null)return;
        try {player.Play();}
        catch(Exception) {player.Dispose();player=null;}
    }
    internal static byte[] KeySound(int volume)
    {
        const int rate=44100,n=2117;
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        w.Write("RIFF"u8); w.Write(36+2*n); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(2*rate); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(n*2);
        var rng=new Random(51);
        double Tap(double x) => x<0?0:(rng.NextDouble()*2-1)*Math.Exp(-x*640)*.55+
            .41*Math.Sin(2*Math.PI*660*x)*Math.Exp(-x*155)+.25*Math.Sin(2*Math.PI*2530*x)*Math.Exp(-x*405);
        for(int i=0;i<n;i++)
        {
            double t=(double)i/rate;
            double sample=(Tap(t)+.63*Tap(t-.009))*volume/100;
            w.Write((short)(Math.Clamp(sample,-1,1)*30000));
        }
        return stream.ToArray();
    }
    private void DetachDesk()
    {
        if(!attached)return;
        attached=false;single.Stop();
        if(listeningKeys)Listen(false);
        if(IsHandleCreated && registeredFind)UnregisterHotKey(Handle,7001);
        if(IsHandleCreated && registeredTasks)UnregisterHotKey(Handle,7002);
        listeningKeys=registeredFind=registeredTasks=false;
    }
    private void DisposeDesk()
    {
        DetachDesk();single.Dispose();deskSprites?.Dispose(); player?.Dispose();keyStream?.Dispose();
        toolsWindow?.Dispose(); chatWindow?.Dispose();
    }
}
