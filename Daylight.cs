using System.Windows;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // 只改界面专用画刷，不对整个窗口做反色，避免改变实物预览、色板和拾色器。
        static readonly SolidColorBrush inkMain = B(Tone("F8F8F9FF")), inkSub = B(Tone("DCC9CBD2")),
            inkNav = B(Tone("C9DDE4F6")), inkButton = B(buttonText),
            paper = B(Tone("090A0C")), headerInk = B(Tone("D0C1CADA"));
        static readonly Brush daylightPage = Wash(75, "F7F9FD","E8EDF4","F3F6FA");
        static readonly Brush inset = Wash(90,"25101418","6C0A0C10").Clone();
        static readonly Brush stagePaper = Wash(76,"F02A2B30","ED1A1B20","F0121316").Clone();

        void SetDaylight(bool light)
        {
            daylight = light;
            inkMain.Color = light ? Tone("162237") : TextColor;
            inkSub.Color = light ? Tone("49596D") : SubColor;
            inkNav.Color = light ? Tone("30415A") : Tone("C9DDE4F6");
            inkButton.Color = light ? Tone("25354B") : buttonText;
            headerInk.Color = light ? Tone("53667D") : Tone("D0C1CADA");
            paper.Color = light ? Tone("FBFCFF") : BackgroundColor;
            ChangeStops(RailFill,Tone(light?"FCFFFFFF":"F3343438"),Tone(light?"FAE8EEF6":"F31A1B1F"),Tone(light?"FADAE3EF":"EC101114"));
            ChangeStops(GlassFill,Tone(light?"F8FFFFFF":"EA28292C"),Tone(light?"F4FAFCFF":"EF1B1C20"),Tone(light?"F5EDF2FA":"F1121316"));
            ChangeStops(GlassEdge,Tone(light?"B3FFFFFF":"57FFFFFF"),Tone(light?"6091A2BB":"21B5BAC2"),Tone(light?"6191A2BB":"3F5F6369"));
            ChangeStops(inset,Tone(light?"B0FFFFFF":"25101418"),Tone(light?"83F4F7FE":"6C0A0C10"));
            ChangeStops(stagePaper,Tone(light?"F8FFFFFF":"F02A2B30"),Tone(light?"FAF3F6FC":"ED1A1B20"),Tone(light?"F5E8EEF6":"F0121316"));
            ChangeStops(buttonGlass,Tone(light?"FFFFFFFF":"F02F3035"),Tone(light?"FFE9EFF8":"F01D1E22"));
            Resources["ControlInk"] = inkMain.Clone();
            Resources["ControlFace"] = light ? B(Tone("F4F7FC")) : B(Tone("202732"));
            Resources["ItemHover"] = B(Tone(light?"DBE8FA":"354052"));
            overview.ChangeSurface(light);
            appliedAccent = null;
            if (appearance != null) ApplyAppearance(appearance);
            else ((System.Windows.Controls.Grid)Content).Background = light ? daylightPage : PageFill;
            if (light && !appliedAccent.HasValue) ThemeLight.Color = Tone("A12343");
            ModeIcon();
        }
    }
}

