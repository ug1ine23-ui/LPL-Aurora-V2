using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        readonly int[] modes =
        {
            6,
            7,
            8,
            1,
            2,
            3,
            4,
            5
        };
        readonly List<Button> modeTabs = new List<Button>();
        readonly List<ComboBox> outputs = new List<ComboBox>();
        readonly List<TextBox> values = new List<TextBox>();
        readonly List<CheckBox[]> stages = new List<CheckBox[]>();
        StackPanel paramsArea, settingsBody;
        ComboBox firstKey, secondKey, priority, travelType;
        TextBox timeField;
        TextBlock keyState, keyHint, keyExample, bindInfo;
        Button fetchKeys, applyKeys, clearKeys, undoKeys, stopForKeys;
        KeyDef[] keyOptions;
        int keyMode = 6;
        bool keyWriting, awaitingLightStop;
        int advancedCap;
        static readonly int[] travelOffsets =
        {
            5,
            9,
            11,
            13,
            15,
            17
        };
        byte[][] keySnapshot, undoSource, undoTarget;
        static string KLabel(KeyDef k)
        {
            return (k.Label == "SHIFT" || k.Label == "ALT" ? (k.X < 8 ? "左 " : "右 ") : "") + k.Label;
        }

        ComboBox Dropdown(string[] labels, int index, int width)
        {
            var box = new ComboBox
            {
                Width = width,
                Margin = new Thickness(0, 5, 10, 8),
                ItemsSource = labels,
                SelectedIndex = index
            };
            return box;
        }

        ComboBox KeysMenu(int code, bool empty = false)
        {
            var names = keyOptions.Select(KLabel).ToList();
            if (empty)
                names.Insert(0, "未使用");
            int n = Array.FindIndex(keyOptions, k => k.Code == code);
            return Dropdown(names.ToArray(), n + (empty ? 1 : 0), 112);
        }

        void Field(Panel row, string name, Control item)
        {
            var panel = Stack();
            panel.Children.Add(Sub(name));
            panel.Children.Add(item);
            row.Children.Add(panel);
        }

        FrameworkElement BuildPerformance()
        {
            keyOptions = keyboard.Keys.Where(k => k.Code != 0).ToArray();
            var body = Stack();
            settingsBody = Stack();
            settingsBody.Children.Add(CreateModePanel());
            var details = Stack();
            paramsArea = Stack();
            details.Children.Add(paramsArea);
            keyExample = Text("", 14, true, AccentColor);
            Add(details, keyExample, 10);
            bindInfo = Sub("");
            Add(details, bindInfo);
            settingsBody.Children.Add(Card(details));
            body.Children.Add(settingsBody);
            var actions = Stack();
            var buttons = new WrapPanel();
            // 实时输出和逐键查询共用设备通道，切换手感不应打断用户的灯效。
            stopForKeys = Button("停止同步并读取", () => Run(StopAndRestore));
            stopForKeys.ToolTip = "恢复实时输出前的灯效，再读取选中的按键。手感仍需另行确认。";
            buttons.Children.Add(stopForKeys);
            fetchKeys = Button("读取当前配置", () =>
            {
                suggestion = null;
                KeyAction(ReadKeys);
            });
            applyKeys = Button("应用并回读", () => KeyAction(() => ApplyKeys(false, false)), true);
            clearKeys = Button("解除绑定", () => KeyAction(() => ApplyKeys(true, false)));
            undoKeys = Button("撤销上次应用", () => KeyAction(() => ApplyKeys(false, true)));
            foreach (var b in new[]
            {
                fetchKeys,
                applyKeys,
                clearKeys,
                undoKeys
            })
                buttons.Children.Add(b);
            keyState = Text("", 12, true);
            Add(actions, keyState, 7);
            actions.Children.Add(buttons);
            var warning = HelpDot("修改按键前", "需要先停止灯光实时输出。连接后读取当前配置，应用时会核对设备值，再确认并回读。部分游戏或赛事限制高级按键，请遵守对应规则。");
            buttons.Children.Add(warning);
            var wrap = new DockPanel();
            var footer = Card(actions);
            footer.Padding = new Thickness(15, 9, 15, 3);
            footer.Margin = new Thickness(0, 6, 0, 0);
            DockPanel.SetDock(footer, Dock.Bottom);
            wrap.Children.Add(footer);
            wrap.Children.Add(Scroll(body));
            ShowKeyMode(8);
            return wrap;
        }

        void TargetChanged()
        {
            keySnapshot = undoSource = undoTarget = null;
            advancedCap = 0;
            if (keyState == null)
                return;
            if (device.Connected)
                ClearDeviceFields();
            keyState.Text = !device.Connected ? "离线编辑   /   连接键盘后可读取当前配置。" : live ? "请先停止实时灯光输出。" : "尚未读取   /   请先读取所选按键的配置。";
            if (suggestion == null)
                KeyExample();
            else
                LoadProfile();
            KeyButtons();
            UpdateFocusRings();
            if (currentPage == "性能设置")
                QueueRead();
        }

        void ClearDeviceFields()
        {
            // 等待读取时清空旧读数，保留用户刚点选的手感。
            loadingTravel = true;
            try
            {
                foreach (var value in values)
                    value.Text = "";
            }
            finally { loadingTravel = false; }
            foreach (var output in outputs)
                output.SelectedIndex = 0;
            foreach (var row in stages)
                foreach (var flag in row)
                    flag.IsChecked = false;
            if (timeField != null)
                timeField.Text = "";
            if (keyMode == 1 || keyMode == 2)
                bindInfo.Text = "读取按键后显示键程限制。";
            if (priority != null)
                priority.SelectedIndex = 0;
        }

        void KeyButtons()
        {
            if (fetchKeys == null)
                return;
            bool idle = !busy && !closing;
            bool can = idle && device.Connected && !live && !testing && mapped >= 60;
            stopForKeys.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
            stopForKeys.IsEnabled = idle && device.Connected && live;
            fetchKeys.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
            settingsBody.IsEnabled = idle;
            bool edit = !device.Connected || keySnapshot != null && !live;
            foreach (var field in values)
                field.IsReadOnly = !edit;
            if (timeField != null)
                timeField.IsReadOnly = !edit;
            if (travelDial != null)
            {
                travelDial.IsEnabled = travelType.IsEnabled = edit;
                foreach (var option in profileButtons)
                    option.IsEnabled = !device.Connected || mapped >= 60;
            }
            if (priority != null)
                priority.IsEnabled = edit;
            foreach (var output in outputs)
                output.IsEnabled = edit;
            foreach (var row in stages)
                foreach (var flag in row)
                    flag.IsEnabled = edit;
            fetchKeys.IsEnabled = can;
            applyKeys.IsEnabled = can && keySnapshot != null && TravelWarning() == null;
            clearKeys.Visibility = keyMode == 8 ? Visibility.Collapsed : Visibility.Visible;
            clearKeys.IsEnabled = can && keySnapshot != null && keySnapshot.Any(x => x[4] != 0);
            undoKeys.IsEnabled = can && undoSource != null;
            if ((!device.Connected || live) && keySnapshot != null)
            {
                if (!device.Connected)
                    ClearDeviceFields();
                TargetChanged();
                return;
            }

            if (idle && device.Connected && mapped < 60)
                keyState.Text = "键位映射不足，按键设置已锁定。";
            else if (idle && live)
            {
                awaitingLightStop = true;
                keyState.Text = "实时灯光同步中，可预览手感。停止同步后才能读取和应用。";
            }
            else if (idle && awaitingLightStop)
            {
                awaitingLightStop = false;
                TargetChanged();
            }
        }

        void KeyAction(Func<Task> f)
        {
            if (pendingRead != null)
                pendingRead.Stop();
            Run(async delegate
            {
                try
                {
                    await f();
                }
                catch (Exception ex)
                {
                    keySnapshot = undoSource = undoTarget = null;
                    advancedCap = 0;
                    ClearDeviceFields();
                    RefreshTravel();
                    keyState.Text = ex.Message;
                    Log("按键设置 · " + ex.Message);
                }
            });
        }

        bool PairMode
        {
            get
            {
                return keyMode == 6 || keyMode == 7;
            }
        }

        void ShowKeyMode(int mode)
        {
            int keep = firstKey == null ? -1 : firstKey.SelectedIndex;
            if (travelDial != null)
            {
                travelDial.Release();
                travelDial = null;
                Array.Clear(travelCards, 0, travelCards.Length);
                Array.Clear(rangeFill, 0, rangeFill.Length);
                Array.Clear(rangeLines, 0, rangeLines.Length);
                Array.Clear(rangeLabels, 0, rangeLabels.Length);
                travelLegend = travelHelp = draftLabel = null;
            }

            suggestion = null;
            travelScope = null;
            singleField = useCanvasKey = null;
            deadToggle = null;
            deadFields = null;
            Array.Clear(profileButtons, 0, profileButtons.Length);
            ModeList(mode != 8);
            keyMode = mode;
            paramsArea.Children.Clear();
            values.Clear();
            stages.Clear();
            outputs.Clear();
            priority = travelType = secondKey = null;
            timeField = null;
            for (int i = 0; i < modes.Length; i++)
            {
                var b = modeTabs[i];
                b.BorderBrush = B(modes[i] == mode ? AccentColor : LineColor);
                b.Background = modes[i] == mode ? ActionFill : B(Color.FromArgb(180, 44, 46, 62));
                b.Foreground = B(modes[i] == mode ? BackgroundColor : TextColor);
            }

            string[] descriptions =
            {
                "",
                "给四个输出键分别指定按下、保持、回弹的触发阶段。按行选择，未使用的行保持空白。",
                "随按压深度依次触发三个输出，行程从浅到深设置。",
                "短按和长按分别输出不同按键，分界时间可调。",
                "按一次锁定输出，再按一次解除。",
                "分别指定按下和松开时的输出。",
                "同时按住两个方向时，由键盘决定保留哪一个。先选一对按键，再选择优先方式。",
                "两键同时按下时，更深的键优先。两键都压到底时可同时触发。",
                "建议值可微调，点键帽可切回单键。"
            };
            keyHint.Text = descriptions[mode] + (PairMode ? "  Ctrl + 点击选择第二键。" : "");
            bindInfo.Text = "";
            var line = new WrapPanel();
            firstKey = KeysMenu(4);
            if (keep >= 0)
                firstKey.SelectedIndex = keep;
            if (mode == 8)
                AddScope(line);
            Field(line, PairMode ? "第一键" : "目标按键", firstKey);
            if (mode == 8)
                singleField = (FrameworkElement)firstKey.Parent;
            if (PairMode)
            {
                secondKey = KeysMenu(keyOptions[firstKey.SelectedIndex].Code == 7 ? 4 : 7);
                Field(line, "第二键", secondKey);
                if (mode == 6)
                {
                    priority = Dropdown(new[] { "后按优先", "第一键优先", "第二键优先", "相互抵消" }, 0, 160);
                    Field(line, "冲突处理", priority);
                    priority.SelectionChanged += (s, e) => KeyExample();
                }

                timeField = Input("0", 118);
                Field(line, "延迟  0–50 ms", timeField);
                var presets = new WrapPanel();
                foreach (var pair in new[]
                {
                    new[]
                    {
                        4,
                        7
                    },
                    new[]
                    {
                        26,
                        22
                    },
                    new[]
                    {
                        80,
                        79
                    },
                    new[]
                    {
                        82,
                        81
                    }
                })
                {
                    int i = Array.FindIndex(keyOptions, k => k.Code == pair[0]), j = Array.FindIndex(keyOptions, k => k.Code == pair[1]);
                    presets.Children.Add(Button(KLabel(keyOptions[i]) + "   /   " + KLabel(keyOptions[j]), () =>
                    {
                        firstKey.SelectedIndex = i;
                        secondKey.SelectedIndex = j;
                    }));
                }

                Add(paramsArea, Section("常用键对"), 10);
                paramsArea.Children.Add(presets);
                secondKey.SelectionChanged += (s, e) => TargetChanged();
                bindInfo.Text = "按键由设备布局定位。两端已有不同配对时会停止写入，解除绑定也会检查两端。";
            }
            else
            {
                if (mode == 8)
                {
                    travelType = Dropdown(new[] { "标准触发", "快速触发 RT" }, 0, 148);
                    Field(line, "触发模式", travelType);
                }

                if (mode >= 3 && mode <= 5)
                {
                    timeField = Input(mode == 5 ? "0" : "200", 120);
                    Field(line, mode == 5 ? "延迟  0–50 ms" : "时间  0–1000 ms", timeField);
                }

                var use = Button("使用画布选中的键", () =>
                {
                    var keys = keyboard.Keys.Where(k => k.Selected).ToList();
                    if (keys.Count != 1 || keys[0].Code == 0)
                    {
                        keyState.Text = "请在灯光工作室单选一个标准按键。";
                        return;
                    }

                    firstKey.SelectedIndex = Array.IndexOf(keyOptions, keys[0]);
                });
                use.Margin = new Thickness(0, 18, 0, 8);
                use.Padding = new Thickness(8, 6, 8, 6);
                use.Content = "用画布选键";
                use.ToolTip = "从单键与灯效带入已选中的一个标准键";
                if (mode == 8)
                    useCanvasKey = use;
                line.Children.Add(use);
            }

            if (mode != 8)
                Add(paramsArea, line, 10);
            firstKey.SelectionChanged += (s, e) =>
            {
                if (!loadingTravel)
                {
                    suggestion = null;
                    NewTarget();
                }
            };
            if (mode == 8)
            {
                paramsArea.Children.Add(ProfileChoices());
                paramsArea.Children.Add(TravelEditor(line));
                bindInfo.Text = "按实读行程校验。分组时分别保留每颗键的死区和校准。";
            }
            else if (mode <= 5)
            {
                var row = new WrapPanel();
                if (mode == 1 || mode == 2)
                {
                    for (int i = 0; i < (mode == 1 ? 2 : 3); i++)
                    {
                        var field = Input((mode == 1 ? new[] { "1.5", "3" } : new[] { "0.5", "1", "1.5" })[i], 110);
                        Field(row, "触发点 " + (i + 1) + "  mm", field);
                        values.Add(field);
                    }

                    Add(paramsArea, row, 10);
                    row = new WrapPanel();
                }

                int count = new[]
                {
                    0,
                    4,
                    3,
                    2,
                    1,
                    2
                }[mode];
                for (int i = 0; i < count; i++)
                {
                    var output = KeysMenu(mode == 1 ? 0 : 4 + i, true);
                    outputs.Add(output);
                    if (mode == 1)
                    {
                        var flags = new CheckBox[7];
                        stages.Add(flags);
                        var strip = new WrapPanel();
                        strip.Children.Add(output);
                        for (int j = 0; j < 7; j++)
                        {
                            var cb = new CheckBox
                            {
                                Content = new[]
                                {
                                    "浅按",
                                    "保持",
                                    "深按",
                                    "保持",
                                    "回深",
                                    "保持",
                                    "回浅"
                                }[j],
                                Foreground = inkMain,
                                VerticalAlignment = VerticalAlignment.Center,
                                Margin = new Thickness(3, 0, 8, 2)
                            };
                            flags[j] = cb;
                            strip.Children.Add(cb);
                        }

                        paramsArea.Children.Add(strip);
                    }
                    else
                        Field(row, mode == 3 ? (i == 0 ? "短按" : "长按") : mode == 5 ? (i == 0 ? "按下" : "松开") : "输出 " + (i + 1), output);
                }

                if (mode != 1)
                    Add(paramsArea, row, 8);
                bindInfo.Text = "仅配置标准键输出。其他类型的已有绑定会受到保护。";
            }

            bindInfo.Visibility = keyExample.Visibility = mode == 8 ? Visibility.Collapsed : Visibility.Visible;
            TargetChanged();
            TriggerVisibility();
        }

        void KeyExample()
        {
            if (firstKey == null || firstKey.SelectedIndex < 0)
                return;
            string a = KLabel(keyOptions[firstKey.SelectedIndex]);
            if (PairMode)
            {
                string b = KLabel(keyOptions[secondKey.SelectedIndex]);
                keyExample.Text = a == b ? "请选择不同的两个键" : keyMode == 7 ? a + "  +  " + b + "     /     比较按压深度，双触底时两键同时输出" : "按住 " + a + " 再按 " + b + "    →    " + new[]
                {
                    b,
                    a,
                    b,
                    "无输出"
                }[priority.SelectedIndex] + "          按住 " + b + " 再按 " + a + "    →    " + new[]
                {
                    a,
                    a,
                    b,
                    "无输出"
                }[priority.SelectedIndex];
            }
            else if (keyMode == 8)
            {
                bool rt = travelType.SelectedIndex == 1;
                for (int i = 0; i < values.Count; i++)
                    values[i].IsEnabled = i >= 4 || (i == 0 ? !rt : rt);
                RefreshTravel();
                keyExample.Text = ScopeLabel() + "    /    " + (rt ? "快速触发 RT" : "标准触发");
            }
            else
                keyExample.Text = a + "    /    " + KeyProtocol.Names[keyMode];
        }

        KeyDef[] Targets()
        {
            if (live || testing || !device.Connected || mapped < 60)
                throw new IOException("请先连接设备、确认键位映射并停止实时输出。");
            var a = keyOptions[firstKey.SelectedIndex];
            var keys = GroupTravel ? TravelTargets() : PairMode ? new[]
            {
                a,
                keyOptions[secondKey.SelectedIndex]
            }

            : new[]
            {
                a
            };
            if (GroupTravel && keys.Length != (travelScope.SelectedIndex == 2 ? 26 : 4))
                throw new IOException("分组键数不符，已停止。");
            if (keys.Distinct().Count() != keys.Length)
                throw new IOException("请勿重复选择同一按键。");
            foreach (var k in keys)
                if (k.Slot < 0 || k.Slot >= device.KeyCodes.Length || device.KeyCodes[k.Slot] != k.Code || device.KeyCodes.Count(c => c == k.Code) != 1)
                    throw new IOException(KLabel(k) + " 是改键、重复或未匹配的键位。已阻止写入。");
            return keys;
        }

        async Task<byte[][]> ReadCurrent()
        {
            var keys = Targets();
            var result = new byte[keys.Length][];
            for (int i = 0; i < keys.Length; i++)
            {
                if (keys.Length > 2)
                    keyState.Text = "正在核对 " + ScopeLabel() + "    " + (i + 1) + " / " + keys.Length;
                result[i] = await device.ReadSetting(keys[i].Slot, keyMode == 8 ? 4 : 6);
            }
            return result;
        }

        void DisplaySetting(byte[][] data)
        {
            var p = data[0];
            if (keyMode == 8)
            {
                loadingTravel = true;
                try
                {
                    travelType.SelectedIndex = p[4];
                    for (int i = 0; i < 6; i++)
                    {
                        int offset = travelOffsets[i], value = AuroraDevice.U16(p, offset);
                        // 不把一组中的第一颗键当成整组读数。差异值保留为空，需用户明确给值。
                        bool mixed = data.Any(x => AuroraDevice.U16(x, offset) != value || i < 4 && x[4] != p[4]);
                        values[i].Text = mixed ? "" : Mm(value);
                    }
                }
                finally { loadingTravel = false; }
            }
            else if (p[4] != 0)
            {
                if (PairMode)
                {
                    if (p[4] == keyMode)
                    {
                        timeField.Text = AuroraDevice.U16(p, 11).ToString();
                        if (keyMode == 6)
                            priority.SelectedIndex = p[13];
                    }
                }
                else
                {
                    for (int i = 0; i < outputs.Count; i++)
                    {
                        int code = AuroraDevice.U16(p, 5 + i * 2);
                        int index = Array.FindIndex(keyOptions, k => k.Code == code);
                        if (index < 0 && code != 0)
                            throw new IOException("含不支持的组合键，保留原绑定。");
                        outputs[i].SelectedIndex = index + 1;
                        if (keyMode == 1)
                            for (int j = 0; j < 7; j++)
                                stages[i][j].IsChecked = (p[13 + i] & KeyProtocol.Bits[j]) == KeyProtocol.Bits[j];
                    }

                    for (int i = 0; i < values.Count; i++)
                        values[i].Text = (AuroraDevice.U16(p, (keyMode == 1 ? 17 : 11) + 2 * i) / 1000m).ToString("0.000", CultureInfo.InvariantCulture);
                    if (timeField != null)
                        timeField.Text = AuroraDevice.U16(p, p.Length - 2).ToString();
                }
            }

            KeyExample();
        }

        // 先清除上一个键的读数。异步返回后只接受仍属于当前选键和当前模式的数据。
        async Task ReadKeys()
        {
            keySnapshot = undoTarget = undoSource = null;
            advancedCap = 0;
            ClearDeviceFields();
            RefreshTravel();
            keyState.Text = "正在读取…";
            var keys = Targets();
            int mode = keyMode;
            var result = await ReadCurrent();
            if (mode == 1 || mode == 2)
                advancedCap = KeyProtocol.ReportedLimit(await device.ReadSetting(keys[0].Slot, 4));
            if (closing || !device.Connected || mode != keyMode || !keys.SequenceEqual(Targets()))
                return;
            string desc = keyMode == 8 ? (result[0][4] == 1 ? "RT 快速触发" : "标准触发") : String.Join(" / ", result.Select(x => KeyProtocol.Names[x[4]]));
            try
            {
                KeyProtocol.CheckBinding(result, keyMode);
                if (PairMode && result[0][4] != 0 && result.Where((p, i) => AuroraDevice.U16(p, 7) != keys[i].Code).Any())
                    throw new IOException("此配对包含自定义输出键，保留原配置。");
                DisplaySetting(result);
            }
            catch (Exception e)
            {
                throw new IOException(desc + "  ·  " + e.Message);
            }

            keySnapshot = result;
            if (mode == 8 && suggestion != null)
                LoadProfile();
            else
                RefreshTravel();
            if (mode == 1 || mode == 2)
                bindInfo.Text = advancedCap > 0 ? "设备报告键程 " + Mm(advancedCap) + " mm，触发点从浅到深设置。" : "键盘未报告键程上限，按原协议校验。";
            if (mode != 8 && result.All(p => p[4] == 0))
                desc = "未绑定 · 可新建";
            if (GroupTravel)
                desc = (result.Any(p => p[4] != result[0][4]) ? "原触发模式不同，" : "") + "逐键保留死区和校准";
            keyState.Text = (GroupTravel ? ScopeLabel() : String.Join(" + ", keys.Select(KLabel))) + "    /    已读取   ·   " + desc;
            Log(keyState.Text);
        }

        static int DraftTravel(TextBox field)
        {
            decimal v;
            if (!decimal.TryParse(field.Text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) || v < 0 || v > 3.4m || v * 1000 != Decimal.Truncate(v * 1000))
                return -1;
            return (int)(v * 1000);
        }

        static int TravelValue(TextBox field)
        {
            int n = DraftTravel(field);
            if (n < 0)
                throw new ArgumentException("行程请填写 0–3.400 mm，最多三位小数。");
            return n;
        }

        byte[][] BuildSetting(KeyDef[] keys, bool clear)
        {
            if (clear)
                return keys.Select(k => KeyProtocol.Header(k.Slot, 6, 0)).ToArray();
            int ms = 0;
            if (timeField != null && !int.TryParse(timeField.Text, out ms))
                throw new ArgumentException("时间请填写整数毫秒。");
            var a = keys[0];
            if (PairMode)
                return KeyProtocol.Pair(a.Slot, keys[1].Slot, a.Code, keys[1].Code, keyMode, priority == null ? 0 : priority.SelectedIndex, ms);
            int[] mm = keyMode == 8 ? null : values.Select(TravelValue).ToArray();
            if (keyMode == 8)
            {
                bool rt = travelType.SelectedIndex == 1;
                mm = values.Select((v, i) => (i >= 4 ? !GroupTravel : (i == 0 ? !rt : rt)) ? TravelValue(v) : 0).ToArray();
                return KeyProtocol.TravelDraft(keySnapshot, rt, mm, suggestion != null);
            }

            if (advancedCap > 0 && mm.Any(n => n > advancedCap))
                throw new IOException("行程超过该键报告的 " + Mm(advancedCap) + " mm。");
            int[] codes = outputs.Select(o => o.SelectedIndex <= 0 ? 0 : (int)keyOptions[o.SelectedIndex - 1].Code).ToArray();
            var bits = stages.Select(row => row.Select((cb, i) => cb.IsChecked == true ? KeyProtocol.Bits[i] : 0).Sum()).ToArray();
            return new[]
            {
                KeyProtocol.Single(a.Slot, keyMode, codes, mm, bits, ms)
            };
        }

        // DKS 和 MPT 的键程上限存放在另一份触发配置里，提交绑定前要单独核对。
        async Task ApplyKeys(bool clear, bool undo)
        {
            var keys = Targets();
            var old = keySnapshot;
            if (old == null)
                throw new IOException("请先读取配置。");
            byte[][] next;
            try
            {
                next = undo ? undoTarget : BuildSetting(keys, clear);
            }
            catch (Exception e)
            {
                keyState.Text = e.Message;
                return;
            }

            if (next == null || undo && !KeyProtocol.Equal(old, undoSource))
                throw new IOException("无法撤销，请重新读取。");
            if (KeyProtocol.Equal(next, old))
            {
                keyState.Text = "已与设备一致，无需写入。";
                return;
            }

            string target = GroupTravel ? ScopeLabel() : String.Join(" + ", keys.Select(KLabel));
            string change = undo ? "撤销上次应用" : clear ? "解除高级绑定" : keyMode == 8 ? "调整触发" : KeyProtocol.Names[keyMode];
            string summary = target + "   ·   " + change;
            if (!undo && !clear)
            {
                if (keyMode == 6)
                    summary += "  /  " + priority.SelectedItem;
                if (timeField != null)
                    summary += "  /  " + timeField.Text + " ms";
                if (outputs.Count > 0)
                    summary += "\n输出    " + String.Join("  /  ", outputs.Select(o => o.SelectedItem.ToString()));
                if (keyMode != 8 && values.Count > 0)
                    summary += "\n行程    " + String.Join("  /  ", values.Select(v => v.Text)) + " mm";
            }

            if (keyMode == 8)
                summary += TravelSummary(keys, old, next);
            if (MessageBox.Show(this, summary + "\n\n将修改键盘当前配置，并逐键回读。请勿在写入时拔线。", "确认按键配置", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            keyWriting = true;
            keyState.Text = "正在复查、写入并回读…";
            try
            {
                if ((keyMode == 1 || keyMode == 2) && !clear && !undo)
                {
                    int latest = KeyProtocol.ReportedLimit(await device.ReadSetting(keys[0].Slot, 4));
                    if (latest != advancedCap)
                        throw new IOException("设备键程已改变，请重新读取后调整。");
                }

                await KeyProtocol.Commit(old, next, ReadCurrent, device.WriteSetting);
                keySnapshot = next;
                undoSource = undo ? null : next;
                undoTarget = undo ? null : old;
                suggestion = null;
                DisplaySetting(next);
                keyState.Text = target + "    /    " + change + "  ·  回读一致" + (undo ? "" : "，切换目标或重新读取前可撤销。");
                Log(keyState.Text);
            }
            finally
            {
                keyWriting = false;
            }
        }

        void TestKeyUI()
        {
            var keys = new[]
            {
                new KeyDef("A", 4, 0, 0, 1)
                {
                    Slot = 43
                },
                new KeyDef("D", 7, 0, 0, 1)
                {
                    Slot = 45
                }
            };
            foreach (int mode in modes)
            {
                ShowKeyMode(mode);
                if (applyKeys.IsEnabled || clearKeys.IsEnabled || fetchKeys.IsEnabled)
                    throw new Exception("offline key controls");
                if (mode == 6)
                {
                    priority.SelectedIndex = 3;
                    if (!keyExample.Text.Contains("无输出"))
                        throw new Exception("priority label");
                }

                if (mode == 8)
                {
                    keySnapshot = new[]
                    {
                        KeyProtocol.Travel(KeyProtocol.Header(43, 4, 8), true, 0, 700, 40, 25, 10, 20)
                    };
                    DisplaySetting(keySnapshot);
                    if (!KeyProtocol.Equal(keySnapshot, BuildSetting(keys, false)))
                        throw new Exception("RT read/edit round trip");
                    if (values[0].IsEnabled || !values[1].IsEnabled)
                        throw new Exception("RT fields");
                }
                else
                {
                    if (mode == 1)
                    {
                        outputs[0].SelectedIndex = 2;
                        stages[0][3].IsChecked = true;
                    }

                    var p = BuildSetting(keys, false);
                    ShowKeyMode(mode);
                    DisplaySetting(p);
                    if (!KeyProtocol.Equal(p, BuildSetting(keys, false)))
                        throw new Exception("advanced read/edit round trip " + mode);
                }
            }

            ShowKeyMode(6);
        }
    }
}
