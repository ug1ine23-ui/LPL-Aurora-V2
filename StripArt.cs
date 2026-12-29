using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace AuroraLite
{
    // One nibble per column, low bit at the top. Designed for four physical rows.
    internal sealed class StripArt
    {
        static readonly Dictionary<char, string> Font = new Dictionary<char, string>
        {
            {
                'A',
                "E55E"
            },
            {
                'B',
                "FBB4"
            },
            {
                'C',
                "6999"
            },
            {
                'D',
                "F996"
            },
            {
                'E',
                "FBB9"
            },
            {
                'F',
                "F551"
            },
            {
                'G',
                "69DA"
            },
            {
                'H',
                "F44F"
            },
            {
                'I',
                "9F9"
            },
            {
                'J',
                "4897"
            },
            {
                'K',
                "F669"
            },
            {
                'L',
                "F888"
            },
            {
                'M',
                "F242F"
            },
            {
                'N',
                "F24F"
            },
            {
                'O',
                "6996"
            },
            {
                'P',
                "F552"
            },
            {
                'Q',
                "69DE"
            },
            {
                'R',
                "F55A"
            },
            {
                'S',
                "ABBD"
            },
            {
                'T',
                "11F11"
            },
            {
                'U',
                "7887"
            },
            {
                'V',
                "34843"
            },
            {
                'W',
                "F848F"
            },
            {
                'X',
                "9669"
            },
            {
                'Y',
                "12C21"
            },
            {
                'Z',
                "9DB9"
            },
            {
                '0',
                "F99F"
            },
            {
                '1',
                "2F8"
            },
            {
                '2',
                "DDBB"
            },
            {
                '3',
                "9BBF"
            },
            {
                '4',
                "744F"
            },
            {
                '5',
                "BBDD"
            },
            {
                '6',
                "FDDD"
            },
            {
                '7',
                "1953"
            },
            {
                '8',
                "6BB6"
            },
            {
                '9',
                "BBB7"
            },
            {
                ' ',
                "00"
            },
            {
                '!',
                "B"
            },
            {
                '?',
                "1B3"
            },
            {
                '-',
                "444"
            },
            {
                '+',
                "4E4"
            },
            {
                '.',
                "8"
            },
            {
                '_',
                "888"
            },
            {
                ':',
                "A"
            },
            {
                '/',
                "8421"
            },
            {
                '<',
                "469"
            },
            {
                '>',
                "964"
            },
            {
                '♥',
                "237E732"
            },
            {
                '♡',
                "25A52"
            },
            {
                '*',
                "696"
            },
            {
                '=',
                "AAA"
            }
        };
        // Widen stems, keeping counters and the gaps between glyphs clear on four rows.
        static readonly Dictionary<char, string> BoldFont = new Dictionary<char, string>
        {
            {
                'A',
                "EE55EE"
            },
            {
                'B',
                "FFBBB4"
            },
            {
                'C',
                "669999"
            },
            {
                'D',
                "FF9966"
            },
            {
                'E',
                "FFBBB9"
            },
            {
                'F',
                "FF5551"
            },
            {
                'G',
                "6699DA"
            },
            {
                'H',
                "FF44FF"
            },
            {
                'I',
                "9FF9"
            },
            {
                'J',
                "488977"
            },
            {
                'K',
                "FF6699"
            },
            {
                'L',
                "FF8888"
            },
            {
                'M',
                "FF242FF"
            },
            {
                'N',
                "FF24FF"
            },
            {
                'O',
                "669966"
            },
            {
                'P',
                "FF5522"
            },
            {
                'Q',
                "6699DE"
            },
            {
                'R',
                "FF55AA"
            },
            {
                'S',
                "AABBDD"
            },
            {
                'T',
                "11FF11"
            },
            {
                'U',
                "778877"
            },
            {
                'V',
                "3348433"
            },
            {
                'W',
                "FF848FF"
            },
            {
                'X',
                "996699"
            },
            {
                'Y',
                "122CC221"
            },
            {
                'Z',
                "99DBB9"
            },
            {
                '0',
                "FF99FF"
            },
            {
                '1',
                "2FF8"
            },
            {
                '2',
                "DDDBBB"
            },
            {
                '3',
                "99BBFF"
            },
            {
                '4',
                "7744FF"
            },
            {
                '5',
                "BBBDDD"
            },
            {
                '6',
                "FFDDDD"
            },
            {
                '7',
                "119533"
            },
            {
                '8',
                "66BB66"
            },
            {
                '9',
                "BBBB77"
            },
            {
                ' ',
                "00"
            },
            {
                '!',
                "BB"
            },
            {
                '?',
                "11BB33"
            },
            {
                '-',
                "4444"
            },
            {
                '+',
                "4EE4"
            },
            {
                '.',
                "88"
            },
            {
                '_',
                "8888"
            },
            {
                ':',
                "AA"
            },
            {
                '/',
                "88442211"
            },
            {
                '<',
                "446699"
            },
            {
                '>',
                "996644"
            },
            {
                '♥',
                "2377E7732"
            },
            {
                '♡',
                "2255AA5522"
            },
            {
                '*',
                "A44A"
            },
            {
                '=',
                "AAAA"
            }
        };
        // 只记录本次编辑的工具选择，不增加方案文件字段。
        public bool BrushOnly;
        public bool Bold;
        public readonly int Rows, Cols;
        public Color[] Pixels;
        public int Motion, Rate = 8;
        public string Caption = "";
        public double Phase;
        sealed class Edit
        {
            public Color[] Pixels;
            public int Motion = -1;
            public Color Ink;
            public double Phase;
            public bool Paused;
        }

        readonly List<Edit> history = new List<Edit>();
        public StripArt(int rows, int cols)
        {
            Rows = rows;
            Cols = cols;
            Pixels = Enumerable.Repeat(Colors.Black, rows * cols).ToArray();
        }

        public void Remember()
        {
            if (history.Count == 32)
                history.RemoveAt(0);
            history.Add(new Edit { Pixels = (Color[])Pixels.Clone() });
        }

        // 清空重画与纯色填充都会切到静态。一次撤销还原之前的图案、模式与播放位置。
        public void RememberCanvas()
        {
            Remember();
            var old = history[history.Count - 1];
            old.Motion = Motion;
            old.Ink = Ink;
            old.Phase = Phase;
            old.Paused = Paused;
        }

        public void Solid(Color color)
        {
            RememberCanvas();
            Motion = 0;
            Ink = color;
            Phase = 0;
            Paused = false;
            for (int i = 0; i < Pixels.Length; i++)
                Pixels[i] = color;
        }

        // One undo snapshot per drag. Preserve the drawing even when the picker passes through black.
        public void Recolor(Color ink, bool continuing)
        {
            if (!continuing || history.Count == 0)
                Remember();
            var mask = history[history.Count - 1].Pixels;
            bool blank = !mask.Any(p => p != Colors.Black);
            for (int i = 0; i < Pixels.Length; i++)
                Pixels[i] = blank || mask[i] != Colors.Black ? ink : Colors.Black;
        }

        public void Undo()
        {
            if (history.Count == 0)
                return;
            var old = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            Pixels = old.Pixels;
            if (old.Motion >= 0)
            {
                Motion = old.Motion;
                Ink = old.Ink;
                Phase = old.Phase;
                Paused = old.Paused;
            }
        }

        public string Typeset(string input, Color ink, bool commit)
        {
            if (Rows != 4)
                return "单行灯条只支持绘制。";
            if (String.IsNullOrWhiteSpace(input))
                return "输入英文、数字或 ♥";
            if (input.Contains("|"))
                return "刻到画布只支持单段文字。";
            var issue = Validate(input, false, Bold);
            if (issue != null)
                return issue;
            string bits = Bits(input, Bold);
            if (bits.Length > Cols)
                return "超出 " + (bits.Length - Cols) + " 列，请缩短文字。";
            if (commit)
            {
                Remember();
                for (int i = 0; i < Pixels.Length; i++)
                    Pixels[i] = Colors.Black;
                for (int x = 0; x < bits.Length; x++)
                {
                    int mask = "0123456789ABCDEF".IndexOf(bits[x]);
                    for (int y = 0; y < 4; y++)
                        Pixels[y * Cols + (Cols - bits.Length) / 2 + x] = (mask & (1 << y)) == 0 ? Colors.Black : ink;
                }

                Phase = 0;
            }

            return null;
        }

        // The physical frame is always Rows × Cols. Text lives on an independent virtual strip.
        public string Script = "MANTELLO";
        public Color Ink = Color.FromRgb(255, 68, 100);
        public int Tint;
        public bool Paused;
        string cachedScript, clockText;
        bool cachedBold, clockBold;
        string[] messages;
        static string Bits(string text, bool bold)
        {
            var font = bold ? BoldFont : Font;
            return String.Join("0", text.ToUpperInvariant().Select(c => font[c]));
        }

        public static string Validate(string text, bool pages, bool bold)
        {
            if (String.IsNullOrWhiteSpace(text))
                return "输入英文、数字或 ♥";
            if (text.Length > 180)
                return "最多 180 个字符";
            var parts = text.ToUpperInvariant().Split('|');
            foreach (var part in parts)
            {
                if (String.IsNullOrWhiteSpace(part))
                    return "分隔符两侧都要有内容";
                if (part.Any(c => !Font.ContainsKey(c)))
                    return "支持英文字母、数字、爱心和常用符号。汉字请改用手绘。";
                if (pages)
                {
                    int width = Bits(part.Trim(), bold).Length;
                    if (width > 98)
                        return "本段需要 " + width + " 列，最多 98 列。请用 | 分段或切换到滚动字幕。";
                }
            }

            return null;
        }

        string[] Messages()
        {
            if (cachedScript != Script || cachedBold != Bold)
            {
                cachedBold = Bold;
                messages = Script.Split('|').Select(p => Bits(p.Trim(), Bold)).ToArray();
                scroll = String.Join("00000000", messages);
                int copies = Math.Max(1, Cols / (scroll.Length + 8));
                scroll = scroll.PadRight(Math.Max(scroll.Length + 8, Cols / copies), '0');
                cachedScript = Script;
            }

            return messages;
        }

        string scroll;
        public bool IsText
        {
            get
            {
                return Motion >= 3 && Motion <= 6;
            }
        }

        public double Period
        {
            get
            {
                if (Motion == 3 || Motion == 4)
                {
                    Messages();
                    return scroll.Length;
                }

                if (Motion == 5)
                    return Messages().Length * 32;
                if (Motion == 7)
                    return 32;
                if (Motion == 8)
                    return 2 * Cols;
                return Cols;
            }
        }

        public void Advance(double dt)
        {
            if (!Paused && Motion != 0 && Motion != 6)
                Phase = (Phase + dt * Rate) % Period;
        }

        public Color[] Render(double power, bool mirror, bool flip, Color[] reuse = null)
        {
            return RenderAt(power, mirror, flip, DateTime.Now, reuse);
        }

        internal Color[] RenderAt(double power, bool mirror, bool flip, DateTime now, Color[] reuse = null)
        {
            var frame = reuse != null && reuse.Length == Pixels.Length ? reuse : new Color[Pixels.Length];
            int offset = Motion == 1 ? (int)Phase : Motion == 2 ? -(int)Phase : 0;
            string bits = null;
            int start = 0;
            bool loop = Motion == 3 || Motion == 4;
            if (loop)
            {
                var blocks = Messages();
                bits = scroll;
                start = (blocks.Length == 1 && scroll.Length < Cols ? (scroll.Length - blocks[0].Length) / 2 : blocks[0].Length < Cols ? (Cols - blocks[0].Length) / 2 : 0) + (Motion == 3 ? -1 : 1) * (int)Phase;
            }
            else if (Motion == 5)
            {
                var blocks = Messages();
                bits = blocks[(int)(Phase / 32) % blocks.Length];
                start = (Cols - bits.Length) / 2;
            }
            else if (Motion == 6)
            {
                var time = now.ToString("HH':'mm':'ss", System.Globalization.CultureInfo.InvariantCulture);
                if (time != clockText || clockBold != Bold)
                {
                    clockBits = Bits(time, Bold);
                    clockText = time;
                    clockBold = Bold;
                }

                bits = clockBits;
                start = (Cols - bits.Length) / 2;
            }
            else if (Motion == 7)
                power *= .36 + .64 * (.5 + .5 * Math.Cos(Phase * Math.PI / 16));
            for (int x = 0; x < Cols; x++)
            {
                int u = mirror ? Cols - 1 - x : x;
                int sx = (u + offset + Cols) % Cols;
                int pos = u - start;
                if (loop)
                    pos = ((pos % bits.Length) + bits.Length) % bits.Length;
                int mask = bits != null && pos >= 0 && pos < bits.Length ? "0123456789ABCDEF".IndexOf(bits[pos]) : 0;
                // Each lit dot uses the text ink. Keep legacy Tint in the file for round trips.
                double intensity = power;
                if (Motion == 8)
                {
                    double distance = Math.Abs(u - (Cols - 1) * (1 - Math.Abs(Phase / Cols - 1)));
                    intensity *= .15 + .85 * Math.Max(0, 1 - distance / Math.Max(3, Cols * .22));
                }

                for (int y = 0; y < Rows; y++)
                {
                    int sy = flip ? Rows - 1 - y : y;
                    Color c = bits == null ? Pixels[sy * Cols + sx] : (mask & (1 << sy)) == 0 ? Colors.Black : Ink;
                    frame[y * Cols + x] = ColorMath.Multiply(c, intensity);
                }
            }

            return frame;
        }

        string clockBits;
        public string Pack()
        {
            var rgb = new byte[Pixels.Length * 3];
            for (int i = 0; i < Pixels.Length; i++)
            {
                rgb[i * 3] = Pixels[i].R;
                rgb[i * 3 + 1] = Pixels[i].G;
                rgb[i * 3 + 2] = Pixels[i].B;
            }

            return Motion + "," + Rate + "," + Convert.ToBase64String(rgb) + "," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Caption)) + "," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Script)) + "," + ColorMath.Hex(Ink) + "," + Tint + (Bold ? ",1" : "");
        }

        public static StripArt Unpack(string value, int rows, int cols)
        {
            var a = new StripArt(rows, cols);
            var pieces = value.Split(',');
            if ((pieces.Length != 4 && pieces.Length != 7 && pieces.Length != 8) || !int.TryParse(pieces[0], out a.Motion) || a.Motion < 0 || a.Motion > (pieces.Length == 4 ? 2 : 8) || (rows != 4 && a.IsText) || !int.TryParse(pieces[1], out a.Rate) || a.Rate < 1 || a.Rate > 24)
                throw new FormatException("滚动参数无效");
            byte[] data = Convert.FromBase64String(pieces[2]);
            if (data.Length != a.Pixels.Length * 3)
                throw new FormatException("灯条尺寸不匹配");
            for (int i = 0; i < a.Pixels.Length; i++)
                a.Pixels[i] = Color.FromRgb(data[i * 3], data[i * 3 + 1], data[i * 3 + 2]);
            a.Caption = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(pieces[3]));
            if (a.Caption.Length > 180 || a.Caption.Any(char.IsControl))
                throw new FormatException("文字无效");
            if (pieces.Length == 8)
            {
                if (rows != 4 || pieces[7] != "1")
                    throw new FormatException("字重无效");
                a.Bold = true;
            }

            if (pieces.Length >= 7)
            {
                a.Script = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(pieces[4]));
                if (Validate(a.Script, a.Motion == 5, a.Bold) != null || pieces[5].Length != 7 || pieces[5][0] != '#' || pieces[5].Skip(1).Any(c => !Uri.IsHexDigit(c)) || !int.TryParse(pieces[6], out a.Tint) || a.Tint < 0 || a.Tint > 2)
                    throw new FormatException("字幕参数无效");
                a.Ink = (Color)ColorConverter.ConvertFromString(pieces[5]);
            }

            return a;
        }
    }
}
