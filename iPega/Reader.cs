using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Collections.Generic;

namespace Ipega {
    [StructLayout(LayoutKind.Sequential)]
    struct Reading {
        public uint size,flags,x,y,z,r,u,v,buttons,number,pov,unused1,unused2;
        public static Reading Neutral(){return new Reading{size=52,flags=255,x=32767,y=32767,z=32767,r=32767,pov=65535};}
        public int Hat {get{return pov>=36000?-1:(int)(((pov+2250)/4500)%8);}}
        public int Mask {get{return (int)(buttons&32767);}}
        public bool Same(Reading a){return x==a.x && y==a.y && z==a.z && r==a.r && Mask==a.Mask && pov==a.pov;}
        public static double Unit(uint v){return Math.Max(-1,Math.Min(1,(v-32767.5)/32767.5));}
    }
    sealed class Device {
        [DllImport("winmm.dll",EntryPoint="joyGetDevCapsW",ExactSpelling=true)]
        static extern int Caps(UIntPtr id,IntPtr address,uint len);
        [DllImport("winmm.dll")] static extern uint joyGetNumDevs();
        [DllImport("winmm.dll")] static extern int joyGetPosEx(uint id,ref Reading reading);
        public int Slot=-1;
        public static bool Matches(int vendor,int product,int buttons,int axes,int flags){
            return vendor==0x1949 && product==0x0402 && buttons==15 && axes==4 && (flags&19)==19;
        }
        public int Find(){
            var p=Marshal.AllocHGlobal(728);
            try {
                uint count=joyGetNumDevs();
                for(uint i=0;i<count;i++){
                    if(Caps((UIntPtr)i,p,728)!=0)continue;
                    if(!Matches((ushort)Marshal.ReadInt16(p,0),(ushort)Marshal.ReadInt16(p,2),
                        Marshal.ReadInt32(p,92),Marshal.ReadInt32(p,136),Marshal.ReadInt32(p,128)))continue;
                    Reading test=Reading.Neutral();
                    if(joyGetPosEx(i,ref test)==0)return (int)i;
                }
                return -1;
            }finally{Marshal.FreeHGlobal(p);}
        }
        public bool Read(out Reading result){
            result=Reading.Neutral();
            return Slot>=0 && joyGetPosEx((uint)Slot,ref result)==0;
        }
    }
    sealed class State {
        public Reading Now=Reading.Neutral();
        public int Seen;
        public int[] Last={-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1};
        public int[] Peak=new int[2];
        public List<string> Trail=new List<string>();
        public static int Count(int bits){int n=0;while(bits>0){bits&=bits-1;n++;}return n;}
        public static int Travel(uint a,uint b){
            double x=Reading.Unit(a),y=Reading.Unit(b);
            return (int)Math.Round(Math.Min(1,Math.Sqrt(x*x+y*y))*100);
        }
        public static readonly string[] Compass={"N","NE","E","SE","S","SW","W","NW"};
        void Add(string s){Trail.Insert(0,s);if(Trail.Count>7)Trail.RemoveAt(7);}
        public void Feed(Reading next,int ms){
            int pressed=next.Mask & ~Now.Mask;
            Seen|=next.Mask;
            for(int i=0;i<15;i++)if((pressed & 1<<i)!=0){Last[i]=ms+185;Add("B"+(i+1).ToString("00"));}
            if(next.Hat>=0 && next.Hat!=Now.Hat)Add("D "+Compass[next.Hat]);
            Peak[0]=Math.Max(Peak[0],Travel(next.x,next.y));
            Peak[1]=Math.Max(Peak[1],Travel(next.z,next.r));
            Now=next;
        }
    }
    sealed class Reader : Form {
        const int W=1040,H=802;
        [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        readonly Device input=new Device();
        readonly Extras extras=new Extras();
        readonly Timer poll=new Timer{Interval=16};
        Router router;
        ComboBox outputMode;
        Label routingStatus;
        readonly Stopwatch watch=Stopwatch.StartNew();
        readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
        readonly Rectangle clear=new Rectangle(870,719,139,48);
        State data=new State();
        bool hot,connected;
        float zoom=1;
        int ms;
        bool released;
        static Color C(int rgb){return Color.FromArgb(unchecked((int)0xff000000)|rgb);}
        static readonly Color bg=C(0x0b1019),panel=C(0x141e2c),bed=C(0x0c1420),edge=C(0x2a394d),white=C(0xeff4fe),
            soft=C(0xacbbd0),faint=C(0x8398b5),mint=C(0x61e7cb),lilac=C(0xbaa4ff),sky=C(0x83bdff),gold=C(0xffc188);
        public Reader(bool fixture, bool xboxOnStart=false){
            Text="Pad Reader   /   iPega PG-SW023";BackColor=bg;DoubleBuffered=true;
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            if(!fixture){
                var area=Screen.PrimaryScreen.WorkingArea;
                using(var g=CreateGraphics())zoom=Math.Min(g.DpiX/96f,Math.Min((area.Width-40)/(float)W,(area.Height-112)/(float)H));
            }
            ClientSize=new Size((int)Math.Ceiling(W*zoom),(int)Math.Ceiling(H*zoom));
            if(!fixture){
                router = new Router();
                var footer = new Panel { Height = 36, Dock = DockStyle.Bottom, BackColor = panel };
                ClientSize = new Size(ClientSize.Width, ClientSize.Height + footer.Height);
                outputMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 10, Top = 7, Width = 225,
                    AccessibleName = "Controller output mode" };
                outputMode.Items.AddRange(new object[] { "Monitor only", "Xbox passthrough", "Left stick WASD + right stick mouse" });
                routingStatus = new Label { Left = 248, Top = 10, Width = ClientSize.Width - 255, ForeColor = white, AutoEllipsis = true };
                footer.Controls.Add(outputMode);
                footer.Controls.Add(routingStatus);
                Controls.Add(footer);
                outputMode.SelectedIndexChanged += delegate { router.SetMode((OutputMode)outputMode.SelectedIndex); };
                outputMode.SelectedIndex = xboxOnStart ? 1 : 0;
                poll.Tick+=delegate{Sample();};extras.Listen(Handle);Sample();poll.Start();
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing && !released){released=true;poll.Dispose();if(router!=null)router.Dispose();extras.Dispose();foreach(var f in fonts.Values)f.Dispose();fonts.Clear();}
            base.Dispose(disposing);
        }
        void Sample(){
            long wall=watch.ElapsedMilliseconds;
            ms=(int)(wall%1800000000);
            Reading reading;
            double intervalMs, worstMs;
            string fault;
            input.Slot = router.Snapshot(out reading, out intervalMs, out worstMs, out fault);
            bool up=input.Slot>=0;
            routingStatus.Text = fault ?? (up ? String.Format("Input polling {0:F1} ms average · {1:F1} ms peak", intervalMs, worstMs)
                : "Waiting for iPega Bluetooth");
            int interval=!up?500:WindowState==FormWindowState.Minimized?250:16;
            if(poll.Interval!=interval)poll.Interval=interval;
            if(up!=connected){connected=up;if(!up)extras.Reset();data=new State();Invalidate();}
            if(!up){input.Slot=-1;return;}
            bool changed=!reading.Same(data.Now);
            if(changed)data.Feed(reading,ms);
            for(int i=0;i<15;i++)if(data.Last[i]>=0 && data.Last[i]<=ms){changed=true;data.Last[i]=-1;}
            if(changed && WindowState!=FormWindowState.Minimized)Invalidate();
        }
        void ClearView(){
            extras.Accelerator.ClearPeak();extras.Brake.ClearPeak();
            var old=data.Now;data=new State();if(connected)data.Feed(old,ms);Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e){
            bool h=clear.Contains((int)(e.X/zoom),(int)(e.Y/zoom));
            if(h!=hot){hot=h;Cursor=hot?Cursors.Hand:Cursors.Default;Invalidate();}
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e){hot=false;Cursor=Cursors.Default;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left && clear.Contains((int)(e.X/zoom),(int)(e.Y/zoom)))ClearView();
            base.OnMouseDown(e);
        }
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Delete)ClearView();base.OnKeyDown(e);}
        void Txt(Graphics g,string s,int x,int y,int w,int h,int sz,Color color,bool bold=false,int align=0,bool mono=false){
            int key=sz*4+(bold?2:0)+(mono?1:0);
            Font f;if(!fonts.TryGetValue(key,out f)){
                f=new Font(mono?"Consolas":"Segoe UI",sz,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);fonts.Add(key,f);
            }
            using(var br=new SolidBrush(color))
            using(var fmt=new StringFormat{Alignment=(StringAlignment)align,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
                g.DrawString(s,f,br,new RectangleF(x,y,w,h),fmt);
        }
        static void Box(Graphics g,int x,int y,int w,int h,int radius,Color fill,Color border){
            int d=radius*2;
            using(var path=new GraphicsPath())using(var b=new SolidBrush(fill))using(var p=new Pen(border)){
                path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
                path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);path.CloseFigure();
                g.FillPath(b,path);g.DrawPath(p,path);
            }
        }
        static void Disk(Graphics g,float x,float y,float r,Color fill){
            using(var b=new SolidBrush(fill))g.FillEllipse(b,x-r,y-r,2*r,2*r);
        }
        static void Ring(Graphics g,float x,float y,float r,Color col,float thick=1){
            using(var p=new Pen(col,thick))g.DrawEllipse(p,x-r,y-r,2*r,2*r);
        }
        static void Line(Graphics g,float x,float y,float u,float v,Color col,float t=1){
            using(var p=new Pen(col,t){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,x,y,u,v);
        }
        void Axis(Graphics g,int left,int index,uint a,uint b,Color color){
            int x=left+157,y=263;
            Box(g,left,107,314,316,18,panel,edge);
            Txt(g,index==0?"X / Y":"Z / R",left+18,120,120,32,20,color,true);
            Txt(g,connected?"Peak  "+data.Peak[index]+"%":"—",left+143,122,150,30,14,soft,false,2);
            Disk(g,x,y,93,bed);
            Ring(g,x,y,93,edge,2);Ring(g,x,y,46,edge);
            Line(g,x-92,y,x+92,y,edge);Line(g,x,y-92,x,y+92,edge);
            for(int k=0;k<32;k++){
                double rad=k*Math.PI/16;float c=(float)Math.Cos(rad),s=(float)Math.Sin(rad);
                int d=k%8==0?8:3;
                Line(g,x+c*(93-d),y+s*(93-d),x+c*93,y+s*93,k%8==0?soft:edge,2);
            }
            if(connected){
                float dx=(float)Reading.Unit(a)*82,dy=(float)Reading.Unit(b)*82;
                Line(g,x,y,x+dx,y+dy,color,3);
                Disk(g,x+dx,y+dy,16,Color.FromArgb(42,color));Disk(g,x+dx,y+dy,9,color);Disk(g,x+dx,y+dy,3,bg);
            }
            string axis=index==0?"XY":"ZR";
            for(int i=0;i<2;i++){
                int px=left+19+i*142;
                Box(g,px,370,134,37,8,bed,edge);
                Txt(g,axis[i].ToString(),px+11,370,22,37,17,color,true,0,true);
                Txt(g,connected?(i==0?a:b).ToString():"—",px+30,370,90,37,17,white,true,2,true);
            }
        }
        void Hat(Graphics g){
            int x=520,y=263,dir=data.Now.Hat;
            Box(g,363,107,314,316,18,panel,edge);
            Txt(g,"D-pad",382,120,155,32,20,lilac,true);Txt(g,"POV",548,122,109,30,14,soft,true,2);
            Disk(g,x,y,93,bed);Ring(g,x,y,93,edge,2);
            for(int i=0;i<8;i++){
                var t=g.Save();g.TranslateTransform(x,y);g.RotateTransform(45*i);
                bool on=connected && i==dir;
                Box(g,-16,-83,32,42,9,on?lilac:panel,on?lilac:edge);
                Line(g,-7,-60,0,-67,on?bg:soft,2);Line(g,0,-67,7,-60,on?bg:soft,2);
                g.Restore(t);
            }
            Disk(g,x,y,29,panel);Ring(g,x,y,29,dir<0?edge:lilac,1.5f);
            Txt(g,dir<0?"·":State.Compass[dir],x-27,y-24,54,48,dir<0?32:19,dir<0?faint:lilac,true,1);
            Txt(g,!connected?"—":dir<0?"Centred":(data.Now.pov/100.0).ToString("0.##")+"°",385,370,270,37,17,dir<0?soft:lilac,true,1);
        }
        protected override void WndProc(ref Message m){
            if(!released && extras!=null){
                if(m.Msg==0xfe){extras.Reset();Invalidate();}
                else if(m.Msg==0xff && extras.Receive(m.LParam) && WindowState!=FormWindowState.Minimized)Invalidate();
            }
            base.WndProc(ref m);
        }
        void Trigger(Graphics g,int x,string label,int button,string usage,TriggerField field){
            int bit=1<<(button-1);
            bool held=connected && (data.Now.Mask & bit)!=0;
            bool seen=connected && (data.Seen & bit)!=0;
            bool valid=connected && field.Current>=0;
            Color ink=held?mint:seen?sky:soft;
            Box(g,x,439,481,60,13,panel,held?mint:edge);
            Box(g,x+13,449,55,40,9,held?mint:bed,held?mint:seen?sky:edge);
            Txt(g,label,x+13,448,55,40,19,held?bg:ink,true,1);
            Txt(g,"B"+button.ToString("00"),x+78,448,46,40,16,ink,true,0,true);
            Txt(g,!connected?"—":held?"Down":seen?"Released":"Untested",x+124,448,87,40,14,ink,held);
            Line(g,x+213,452,x+213,486,edge);
            Txt(g,usage,x+227,448,38,40,16,soft,true,0,true);
            if(!valid){
                Txt(g,!connected?"—":extras.Registered?"Awaiting report":"Unavailable",x+265,448,200,40,15,faint,false,2);
                return;
            }
            Txt(g,field.Current.ToString(),x+263,448,42,40,18,field.Current>0?mint:white,true,2,true);
            Line(g,x+320,469,x+376,469,edge,6);
            if(field.Current>0)Line(g,x+320,469,x+320+56*field.Current/255f,469,mint,6);
            Txt(g,"Peak "+field.Peak,x+385,448,82,40,15,field.Peak>0?sky:faint,false,2,true);
        }
        string MidValue(TriggerField field){
            if(!connected || field.Current<0)return "—";
            return field.Intermediate<0?"none":field.Intermediate.ToString();
        }
        void Draw(Graphics g){
            g.Clear(bg);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
            Box(g,31,26,55,55,15,C(0x103532),C(0x235951));
            Ring(g,58,53,17,mint,2);
            Line(g,58,53,68,43,mint,2);Disk(g,58,53,4,mint);Disk(g,68,43,3,mint);
            Txt(g,"Pad Reader",101,15,275,45,28,white,true);
            Txt(g,"iPega  /  PG-SW023     ·     Android Bluetooth",103,55,430,28,15,soft);
            Txt(g,"1949  /  0402",518,31,231,40,15,faint,false,2,true);
            Color stat=connected?mint:gold;
            Box(g,778,28,231,48,20,connected?C(0x103030):C(0x332619),connected?C(0x27524e):C(0x6c4c31));
            Disk(g,800,52,5,stat);
            Txt(g,connected?"Connected   ·   Slot "+input.Slot:"Waiting for pad",811,29,186,44,16,stat,true,1);
            Axis(g,31,0,data.Now.x,data.Now.y,mint);Hat(g);Axis(g,695,1,data.Now.z,data.Now.r,sky);
            Trigger(g,31,"ZL",9,"C5",extras.Brake);
            Trigger(g,528,"ZR",10,"C4",extras.Accelerator);
            Box(g,31,515,978,181,18,panel,edge);
            Txt(g,"Buttons",51,526,170,37,19,white,true);
            Txt(g,State.Count(data.Seen)+" of 15 seen",197,527,250,36,15,soft);
            Disk(g,744,545,5,mint);Txt(g,"Down",756,525,77,39,14,soft);
            Disk(g,828,545,5,sky);Txt(g,"Seen",839,525,60,39,14,soft);
            Ring(g,905,545,5,faint);Txt(g,"Untested",915,525,80,39,14,soft);
            for(int i=0;i<15;i++){
                int x=53+i*63;
                bool held=(data.Now.Mask & 1<<i)!=0;
                bool flash=ms<data.Last[i], seen=(data.Seen & 1<<i)!=0;
                Color fill=held?mint:flash?C(0x205856):seen?C(0x1b304a):bed;
                Box(g,x,574,52,59,11,fill,held||flash?mint:seen?sky:edge);
                Txt(g,(i+1).ToString("00"),x,573,52,56,21,held?bg:flash?mint:seen?sky:soft,true,1,true);
                if(held)Line(g,x+16,622,x+36,622,bg,3);
            }
            int n=State.Count(data.Now.Mask);
            Txt(g,connected?(n==0?"All buttons released":n+" held   ·   "+HeldNames()):"Reconnect the controller to resume.",51,644,608,34,15,n==0?soft:mint,n!=0);
            Txt(g,"Mask  0x"+data.Now.Mask.ToString("X4"),765,644,220,34,15,faint,false,2,true);
            Txt(g,"Recent",31,719,85,44,16,white,true);
            if(data.Trail.Count==0)Txt(g,"Press a button or move the D-pad.",122,719,620,44,15,soft);
            for(int i=0;i<data.Trail.Count;i++){
                string s=data.Trail[i];int x=124+98*i;
                Color col=s[0]=='B'?mint:lilac;
                Box(g,x,722,86,39,10,i==0?Color.FromArgb(35,col):panel,i==0?col:edge);
                Txt(g,s,x,721,86,39,16,i==0?col:soft,true,1,true);
            }
            Box(g,clear.X,clear.Y,clear.Width,clear.Height,12,hot?C(0x25414d):panel,hot?mint:edge);
            Txt(g,"Reset view",clear.X,clear.Y,clear.Width,clear.Height,15,white,true,1);
            Txt(g,extras.Registered?"Read-only   ·   Newest first   ·   No remapping or controller commands":"Read-only   ·   Extra HID fields unavailable",31,767,550,27,13,faint);
            Txt(g,"Last intermediate value     ZL  "+MidValue(extras.Brake)+"     ZR  "+MidValue(extras.Accelerator),578,767,432,27,13,soft,false,2);
        }
        string HeldNames(){
            List<string> s=new List<string>();
            for(int i=0;i<15;i++)if((data.Now.Mask&1<<i)!=0)s.Add("B"+(i+1).ToString("00"));
            return String.Join("  ",s);
        }
        protected override void OnPaint(PaintEventArgs e){e.Graphics.ScaleTransform(zoom,zoom);Draw(e.Graphics);}
        void Preview(){
            connected=true;input.Slot=1;extras.Registered=true;extras.Accelerator.Feed(255);extras.Accelerator.Feed(0);extras.Brake.Feed(255);
            var s=Reading.Neutral();
            s.buttons=0x1;data.Feed(s,10);s.buttons=0x200;data.Feed(s,30);
            s.buttons=0x1108;s.x=50215;s.y=12385;s.z=19203;s.r=42812;s.pov=4500;data.Feed(s,450);ms=1000;
            using(var bmp=new Bitmap(W,H))using(var g=Graphics.FromImage(bmp)){
                Draw(g);bmp.Save("Preview.png",System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        static void Check(bool flag){if(!flag)throw new InvalidOperationException();}
        static void Tests(){
            Check(Marshal.SizeOf(typeof(Reading))==52);
            Check(Marshal.SizeOf(typeof(XboxReport))==12);
            var routed = Reading.Neutral();
            var neutral = XboxReport.FromReading(routed);
            Check(neutral.Buttons==0 && neutral.LeftX==0 && neutral.RightY==0 && DesktopOutput.Wasd(routed,0)==0);
            routed.x=0; routed.y=0; routed.z=65535; routed.r=65535;
            routed.buttons=1u | (1u<<9); routed.pov=4500;
            var xboxReport = XboxReport.FromReading(routed);
            Check(xboxReport.Buttons==0x1009 && xboxReport.RightTrigger==255 && xboxReport.LeftTrigger==0);
            Check(xboxReport.LeftX==-32768 && xboxReport.LeftY==32767 && xboxReport.RightX==32767 && xboxReport.RightY==-32767);
            Check(DesktopOutput.Wasd(routed,0)==3);
            routed.x=32767; routed.y=19000;
            Check(DesktopOutput.Wasd(routed,0)==0 && DesktopOutput.Wasd(routed,1)==1 && DesktopOutput.Wasd(Reading.Neutral(),1)==0);
            var trigger=new TriggerField();
            Check(trigger.Current==-1 && trigger.Peak==-1 && trigger.Feed(0));
            Check(trigger.Feed(255) && trigger.Feed(0) && trigger.Current==0 && trigger.Peak==255 && trigger.Intermediate==-1);
            trigger.ClearPeak();Check(trigger.Peak==0 && !trigger.Feed(0));
            Check(trigger.Feed(127) && !trigger.Feed(256) && trigger.Current==127);
            trigger.ClearPeak();Check(trigger.Peak==127 && trigger.Intermediate==127);
            Check(trigger.Feed(255) && trigger.Feed(0) && trigger.Intermediate==127);
            trigger.ClearPeak();Check(trigger.Intermediate==-1);
            trigger.Reset();Check(trigger.Current==-1 && trigger.Peak==-1);
            Check(Device.Matches(0x1949,0x402,15,4,51) && !Device.Matches(0x1532,0x22b,24,6,51));
            Check(Extras.Match(@"hid#device_vid&00021949_pid&0402&col04") && !Extras.Match(@"hid#device_vid&00021949_pid&0402&col01"));
            var s=Reading.Neutral();var a=new State();
            Check(s.Hat==-1 && State.Travel(s.x,s.y)==0 && State.Travel(65535,0)==100);
            for(int i=0;i<8;i++){s.pov=(uint)(i*4500);Check(s.Hat==i);a.Feed(s,i);}
            s.pov=65535;
            for(int i=0;i<15;i++){s.buttons=1u<<i;a.Feed(s,1000+i);Check(State.Count(a.Seen)==i+1);}
            s.buttons=0x4003;a.Feed(s,2000);Check(State.Count(a.Now.Mask)==3 && a.Trail.Count==7);
            s.buttons=0;a.Feed(s,2100);Check(a.Now.Mask==0 && a.Seen==32767);
        }
        [STAThread]static int Main(string[] args){
            SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();
            if(args.Length>0){
                if(args[0]=="--test"){try{Tests();return 0;}catch{return 1;}}
                if(args[0]=="--preview"){using(var r=new Reader(true))r.Preview();return 0;}
                if(args[0]=="--check"){var d=new Device();d.Slot=d.Find();Reading s;return d.Read(out s)?0:2;}
                if(args[0]!="--xbox")return 3;
            }
            using(var instance=new System.Threading.Mutex(false, @"Local\IpegaPadReader")) {
                bool acquired;
                try { acquired=instance.WaitOne(0); }
                catch(System.Threading.AbandonedMutexException) { acquired=true; }
                if(!acquired)return 0;
                try { using(var r=new Reader(false,args.Length>0))Application.Run(r); }
                finally { instance.ReleaseMutex(); }
            }
            return 0;
        }
    }
}
