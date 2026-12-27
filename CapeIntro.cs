using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AuroraLite {
    // 只在开场时绘制，结束后从视觉树移除 / No render loop after the handoff.
    internal sealed class CapeIntro : FrameworkElement {
        public const double DurationMs=1650;
        public static readonly DependencyProperty TimeProperty=DependencyProperty.Register(
            "Time",typeof(double),typeof(CapeIntro),new FrameworkPropertyMetadata(0.0,FrameworkPropertyMetadataOptions.AffectsRender));
        readonly FrameworkElement destination;
        readonly RadialGradientBrush background=new RadialGradientBrush{
            Center=new Point(.48,.44),GradientOrigin=new Point(.48,.44),RadiusX=.61,RadiusY=.75,
            GradientStops={new GradientStop(Color.FromRgb(47,17,30),0),new GradientStop(Color.FromRgb(17,15,25),.48),new GradientStop(Color.FromRgb(7,9,16),1)}};
        readonly LinearGradientBrush edge=new LinearGradientBrush{
            StartPoint=new Point(0,0),EndPoint=new Point(1,0),
            GradientStops={new GradientStop(Color.FromArgb(0,255,19,58),0),new GradientStop(Color.FromRgb(225,22,61),.22),
                new GradientStop(Color.FromRgb(255,117,116),.39),new GradientStop(Color.FromRgb(233,18,66),.72),new GradientStop(Color.FromArgb(0,255,19,58),1)}};
        static readonly Geometry Lite=Geometry.Parse("M0,0 H2 V9 H9 V11 H0 Z M16,0 H18 V11 H16 Z M25,0 H35 V2 H31 V11 H29 V2 H25 Z M42,0 H51 V2 H44 V4.5 H50 V6.5 H44 V9 H51 V11 H42 Z");
        public CapeIntro(FrameworkElement target) {
            destination=target;
            ClipToBounds=true;
            background.Freeze(); edge.Freeze();
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        }
        public void Play(Action finish) {
            var clock=new DoubleAnimation(0,DurationMs,TimeSpan.FromMilliseconds(DurationMs));
            clock.Completed+=(s,e)=>finish();
            BeginAnimation(TimeProperty,clock);
        }
        static double Ramp(double t,double a,double b){return ColorMath.Clamp((t-a)/(b-a));}
        static double Smooth(double x){return x*x*(3-2*x);}
        static double Out(double x){return 1-Math.Pow(1-x,3);}

        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight,t=(double)GetValue(TimeProperty);
            if(w<1||h<1)return;
            double unit=Math.Min(1.36,Math.Min(w/1180,h/800));
            double fly=Smooth(Ramp(t,1080,1610)),reveal=Smooth(Ramp(t,1370,DurationMs));
            double cx=w*.5,cy=h*.5-42*unit;
            // Backdrop and luminous thread are drawn under the mark as the studio appears.
            dc.PushOpacity(1-reveal);
            dc.DrawRectangle(background,null,new Rect(0,0,w,h));
            DrawWind(dc,w,h,t);
            double letters=Out(Ramp(t,310,735));
            dc.PushOpacity(letters*(1-Smooth(Ramp(t,1000,1270))));
            dc.PushTransform(new TranslateTransform(cx,cy+(116+18*(1-letters))*unit));
            dc.PushTransform(new ScaleTransform(unit,unit));
            dc.PushTransform(new TranslateTransform(-108,0));
            dc.DrawGeometry(Brushes.White,null,Brand.Wordmark);
            dc.Pop();
            double lite=Out(Ramp(t,490,850));
            dc.PushOpacity(lite);
            dc.PushTransform(new TranslateTransform(-25.5,45));
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(255,97,114)),null,Lite);
            dc.Pop();
            var line=new Pen(new SolidColorBrush(Color.FromArgb(135,243,80,102)),1);
            dc.DrawLine(line,new Point(-39,50),new Point(-39-46*lite,50));
            dc.DrawLine(line,new Point(39,50),new Point(39+46*lite,50));
            dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();

            var target=destination.TranslatePoint(new Point(destination.ActualWidth/2,destination.ActualHeight/2),this);
            double enter=Out(Ramp(t,0,590)),size=(181+10*enter)*unit;
            double x=cx-(1-enter)*95*unit;
            double y=cy+(1-enter)*25*unit;
            x+=(target.X-x)*fly;
            y+=(target.Y-y)*fly-80*unit*Math.Sin(fly*Math.PI);
            size+=(destination.ActualWidth-size)*fly;
            dc.PushTransform(new TranslateTransform(x,y));
            dc.PushTransform(new RotateTransform((1-enter)*-12+Math.Sin(fly*Math.PI)*6));
            var rect=new Rect(-size/2,-size/2,size,size);
            double unfurl=Smooth(Ramp(t,0,500));
            if(unfurl<1) {
                // A feathered diagonal reveal follows the fabric from collar to tip.
                double lead=-.23+1.46*unfurl;
                dc.PushOpacityMask(new LinearGradientBrush{
                    StartPoint=new Point(0,.31),EndPoint=new Point(1,.69),
                    GradientStops={new GradientStop(Colors.White,lead-.23),
                        new GradientStop(Color.FromArgb(188,255,255,255),lead-.05),
                        new GradientStop(Colors.Transparent,lead+.23)}});
            }
            dc.DrawImage(Brand.Cape,rect);
            if(unfurl<1)dc.Pop();
            if(t>500&&t<1020) {
                double s=Ramp(t,500,1020)*1.7-.35;
                var sheen=new LinearGradientBrush{StartPoint=new Point(0,.25),EndPoint=new Point(1,.75),
                    GradientStops={new GradientStop(Colors.Transparent,s-.21),new GradientStop(Color.FromArgb(76,255,231,211),s),
                        new GradientStop(Colors.Transparent,s+.14)}};
                dc.PushOpacityMask(new ImageBrush(Brand.Cape));
                dc.DrawRectangle(sheen,null,rect); dc.Pop();
            }
            dc.Pop();dc.Pop();
        }

        void DrawWind(DrawingContext dc,double w,double h,double t) {
            double travel=Out(Ramp(t,0,930)),drift=.08*Math.Sin(t*.003);
            dc.PushOpacity((.48+.52*Math.Sin(Math.PI*Ramp(t,0,1250)))*(1-Smooth(Ramp(t,940,1400))));
            for(int side=0;side<2;side++) {
                dc.PushTransform(side==0?Transform.Identity:new RotateTransform(180,w/2,h/2));
                for(int i=0;i<12;i++) {
                    double k=i/11.0;
                    var curve=new StreamGeometry();
                    using(var c=curve.Open()) {
                        c.BeginFigure(new Point(-.16*w,h*(.18+.44*k+drift)),false,false);
                        c.BezierTo(new Point(w*.14,h*(.95-.32*k)),new Point(w*(.33+drift),h*(.38+.57*k+.35*(1-travel))),new Point(w*.63,1.12*h),true,false);
                    }
                    dc.PushOpacity(i==4?.54:(.035+.14*k));
                    dc.DrawGeometry(null,new Pen(edge,i==4?1.4:.74),curve);
                    dc.Pop();
                }
                for(int i=0;i<30;i++) {
                    double f=(i*.618+t*.00026)%1,px=w*f*.54,py=h*(.38+f*.56+.14*Math.Sin(i*72.83+f*6));
                    dc.PushOpacity((.15+.5*Math.Abs(Math.Sin(i*3.6)))*Math.Sin(f*Math.PI));
                    dc.DrawEllipse(Brushes.Coral,null,new Point(px,py),i%5==0?2:1,.84);
                    dc.Pop();
                }
                dc.Pop();
            }
            dc.Pop();
        }
    }
}
