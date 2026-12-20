using External_Crosshair_Overlay.Config;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace External_Crosshair_Overlay
{
    public partial class ECO_MainGUI : Window
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);

        class Target
        {
            public string Title { get; set; }
            public string Game { get; set; }
            public IntPtr Handle { get; set; }
            public int Id { get; set; }
            public bool Temporary { get; set; }
            public bool IsWindow => Handle != IntPtr.Zero;
            public string Group => IsWindow ? "실행 중인 창" : "저장된 게임";
            public bool Alive
            {
                get
                {
                    int pid;
                    return GetWindowThreadProcessId(Handle, out pid) != 0 && pid == Id;
                }
            }
        }

        readonly OverlayCrosshair overlay = new OverlayCrosshair();
        readonly DispatcherTimer tracker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        ConfigSaver store;
        OverlayConfig config;
        BitmapSource picture;
        RawInput input;
        Target target;
        InputState state = new InputState();
        bool loading = true, adjusting, plusDown, minusDown;

        string savedSnapshot;
        Func<MessageBoxResult> askBeforeLeaving;

        public ECO_MainGUI()
        {
            InitializeComponent();
            // Read our own assembly even when the window is hosted by WindowsSmoke.exe.
            var assembly = typeof(ECO_MainGUI).Assembly;
            var version = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>().Version;
            var build = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "OverlayBuild")?.Value;
            var label = string.IsNullOrEmpty(build) || build == "local" ? "로컬 빌드" : "빌드 #" + build;
            Title += $"  v{version} · {label}";
            askBeforeLeaving = () => MessageBox.Show(this,
                Profile.Text + "의 변경 사항을 저장할까요?\n\n예     ·  저장\n아니요  ·  변경 버리기\n취소   ·  편집 계속",
                "저장하지 않은 변경", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        }

        void OnLoad(object sender, RoutedEventArgs e)
        {
            try
            {
                store = new ConfigSaver(System.Windows.Forms.Application.ExecutablePath,
                    Environment.GetCommandLineArgs().Contains("--documents", StringComparer.OrdinalIgnoreCase));
                input = new RawInput(new WindowInteropHelper(this).Handle, Buttons, OnKey);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "시작 실패");
                Close();
                return;
            }
            PathText.Text = store.FilePath;
            PathText.ToolTip = store.FilePath;
            OverlayConfig initial;
            try { initial = store.Load("Default"); }
            catch (Exception ex)
            {
                MessageBox.Show(this, store.FilePath + "\n" + ex.GetBaseException().Message, "설정 읽기 실패");
                initial = new OverlayConfig();
            }
            LoadProfile(initial);
            Reload(null, null);
            tracker.Tick += (s, args) => Track();
            tracker.Start();
        }

        void OnClosingWindow(object sender, CancelEventArgs e)
        {
            if (config != null && !CanLeaveProfile())
            {
                e.Cancel = true;
                return;
            }
            tracker.Stop();
            input?.Dispose();
            overlay.Close();
        }

        bool CanLeaveProfile()
        {
            if (ColorsValid && savedSnapshot == ConfigSaver.Snapshot(config)) return true;
            var answer = askBeforeLeaving();
            return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && TrySave());
        }

        void Reload(object sender, RoutedEventArgs e)
        {
            Status.ToolTip = null;
            var list = new List<Target> { new Target { Title = "기본 설정", Game = "Default" } };
            try
            {
                foreach (var game in store.SavedGames())
                    list.Add(new Target { Title = game, Game = game });
            }
            catch (Exception ex)
            {
                Status.Text = "설정 읽기 실패  ·  " + ex.GetBaseException().Message;
                Status.ToolTip = Status.Text;
            }
            IntPtr mine = new WindowInteropHelper(this).Handle;
            foreach (var p in Process.GetProcesses())
            using (p)
            {
                try
                {
                    var h = p.MainWindowHandle;
                    if (h == IntPtr.Zero || h == mine || string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                    list.Add(new Target { Id = p.Id, Handle = h, Game = p.ProcessName + ".exe",
                        Title = p.ProcessName + ".exe  ·  " + p.MainWindowTitle + "  (" + p.Id + ")" });
                }
                catch (InvalidOperationException) { } // Exited while enumerating.
                catch (Win32Exception) { }
            }
            var view = new ListCollectionView(list);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Target.Group)));
            Targets.ItemsSource = view;
            SelectCurrent();
        }

        void SelectCurrent()
        {
            var view = (ListCollectionView)Targets.ItemsSource;
            var rows = (List<Target>)view.SourceCollection;
            bool changed = rows.RemoveAll(x => x.Temporary && (!SameGame(x.Game) || target != null)) > 0;
            var current = rows.FirstOrDefault(x => target != null
                ? x.Handle == target.Handle && x.Id == target.Id
                : !x.IsWindow && SameGame(x.Game));
            // A game can close before its first save. Keep that editor selectable until we leave it.
            if (current == null && target == null)
            {
                current = new Target { Game = config.Game, Title = config.Game + "  ·  미저장", Temporary = true };
                rows.Insert(1, current);
                changed = true;
            }
            if (changed) view.Refresh();
            Targets.SelectedItem = current;
            TargetChanged(null, null);
        }

        bool SameGame(string game) => string.Equals(config.Game, game, StringComparison.OrdinalIgnoreCase);

        void TargetChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = Targets.SelectedItem as Target;
            OpenTarget.IsEnabled = item != null;
            OpenTarget.Content = item != null && item.IsWindow ? "연결" : "편집";
        }

        void Attach(object sender, RoutedEventArgs e)
        {
            var item = Targets.SelectedItem as Target;
            if (item == null) return;
            bool same = SameGame(item.Game);
            if (same && target != null && item.Handle == target.Handle && item.Id == target.Id && item.Alive)
                return;
            if (item.IsWindow && !item.Alive)
            {
                Status.Text = "게임이 종료되었습니다. 목록을 새로 고쳐 주세요.";
                SelectCurrent();
                return;
            }
            if (!same && !CanLeaveProfile())
            {
                SelectCurrent();
                return;
            }
            OverlayConfig next = config;
            if (!same)
            {
                try { next = store.Load(item.Game, !item.IsWindow && item.Game != "Default"); }
                catch (Exception ex)
                {
                    Status.Text = "설정 읽기 실패  ·  " + ex.GetBaseException().Message;
                    Status.ToolTip = Status.Text;
                    SelectCurrent();
                    return;
                }
            }
            // The window may have closed during a save prompt.
            if (item.IsWindow && !item.Alive)
            {
                Status.Text = "게임이 종료되었습니다. 목록을 새로 고쳐 주세요.";
                SelectCurrent();
                return;
            }
            target = item.IsWindow ? item : null;
            if (!same) LoadProfile(next);
            else
            {
                SetConnection();
                UpdateOffsets();
                UpdateVisibility();
                Track();
            }
            SelectCurrent();
        }

        void SetConnection()
        {
            adjusting = plusDown = minusDown = false;
            state = new InputState { HideOnRightClick = config.HideOnRightClick };
            state.Buttons(RawInput.CurrentButtons());
            Profile.Text = config.Game == "Default" ? "기본 설정" :
                config.Game + (target == null ? "  ·  편집" : "  ·  연결됨");
            Status.Text = target != null ? "게임 창에 연결했습니다." :
                config.Game == "Default" ? "새 게임은 기본 설정을 사용합니다." : "게임 실행 없이 설정을 편집합니다.";
        }

        void LoadProfile(OverlayConfig value)
        {
            loading = true;
            config = value;
            SetConnection();
            string status = Status.Text;
            Mode.SelectedIndex = (int)value.Reach;
            Arm.Value = value.Length;
            Weight.Value = value.Thickness;
            Gap.Value = value.Gap;
            Dot.Value = value.DotSize;
            ShowLeftArm.IsChecked = value.ShowLeftArm;
            ShowRightArm.IsChecked = value.ShowRightArm;
            ShowTopArm.IsChecked = value.ShowTopArm;
            ShowBottomArm.IsChecked = value.ShowBottomArm;
            ShowLineOutline.IsChecked = value.ShowLineOutline;
            ShowDotOutline.IsChecked = value.ShowDotOutline;
            Alpha.Value = value.Opacity * 100;
            HideOnRightClick.IsChecked = value.HideOnRightClick;
            Scale.Value = value.ImageScale * 100;
            LineBorder.Value = value.OutlineThickness;
            DotBorder.Value = value.DotOutlineThickness;
            LineFill.Value = value.Color;
            LineEdge.Value = value.OutlineColor;
            LinkDotColors.IsChecked = value.LinkDotColors;
            DotFill.Value = value.EffectiveDotColor;
            DotEdge.Value = value.EffectiveDotOutlineColor;
            picture = null;
            // A profile opened offline may point at an unmounted drive.
            if (!string.IsNullOrWhiteSpace(value.Image)) ReadImage(value.Image);
            loading = false;
            Apply();
            savedSnapshot = ConfigSaver.Snapshot(config);
            Status.Text = status;
        }

        void Track()
        {
            if (target != null && !target.Alive)
            {
                var selected = Targets.SelectedItem as Target;
                bool updateSelection = selected == null || (selected.Handle == target.Handle && selected.Id == target.Id);
                target = null;
                Profile.Text = config.Game + "  ·  연결 종료";
                if (updateSelection) SelectCurrent();
                adjusting = false;
                Status.Text = "게임이 종료되었습니다. 현재 설정은 저장할 수 있습니다.";
            }
            overlay.Track(target?.Handle ?? IntPtr.Zero, config.Reach);
        }

        void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => Apply();
        void Changed(object sender, RoutedEventArgs e) => Apply();

        void UpdateDotColors()
        {
            bool linked = LinkDotColors.IsChecked == true;
            bool unlinking = config.LinkDotColors && !linked;
            config.LinkDotColors = linked;
            DotFill.IsEnabled = DotEdge.IsEnabled = !linked;
            if (linked || unlinking)
            {
                // Updating the HEX controls raises ValueChanged. Do not write the
                // displayed pair back to the saved pair, including during unlink.
                loading = true;
                try
                {
                    DotFill.Value = config.EffectiveDotColor;
                    DotEdge.Value = config.EffectiveDotOutlineColor;
                }
                finally { loading = false; }
            }
            else
            {
                if (DotFill.Valid) config.DotColor = DotFill.Value;
                if (DotEdge.Valid) config.DotOutlineColor = DotEdge.Value;
            }
            LinkDotColors.IsEnabled = linked || (DotFill.Valid && DotEdge.Valid);
        }

        bool ColorsValid => LineFill.Valid && LineEdge.Valid && DotFill.Valid && DotEdge.Valid;

        void Apply()
        {
            if (loading) return;
            config.Reach = (Reach)Mode.SelectedIndex;
            config.Length = (int)Arm.Value;
            config.Thickness = (int)Weight.Value;
            config.Gap = (int)Gap.Value;
            config.DotSize = (int)Dot.Value;
            config.ShowLeftArm = ShowLeftArm.IsChecked == true;
            config.ShowRightArm = ShowRightArm.IsChecked == true;
            config.ShowTopArm = ShowTopArm.IsChecked == true;
            config.ShowBottomArm = ShowBottomArm.IsChecked == true;
            config.ShowLineOutline = ShowLineOutline.IsChecked == true;
            config.ShowDotOutline = ShowDotOutline.IsChecked == true;
            config.OutlineThickness = (int)LineBorder.Value;
            config.DotOutlineThickness = (int)DotBorder.Value;
            if (LineFill.Valid) config.Color = LineFill.Value;
            if (LineEdge.Valid) config.OutlineColor = LineEdge.Value;
            UpdateDotColors();
            config.HideOnRightClick = HideOnRightClick.IsChecked == true;
            state.HideOnRightClick = config.HideOnRightClick;
            config.Opacity = Alpha.Value / 100;
            config.ImageScale = Scale.Value / 100;
            Arm.IsEnabled = config.Reach == Reach.Fixed;
            Lines.IsEnabled = picture == null;
            ScalePanel.Visibility = picture == null ? Visibility.Collapsed : Visibility.Visible;
            PictureName.Text = picture == null ? "기본 십자선" : Path.GetFileName(config.Image);
            Preview.Apply(config, picture, true);
            overlay.Sight.Apply(config, picture);
            UpdateOffsets();
            UpdateVisibility();
            Track();
            Status.Text = ColorsValid ? "변경된 설정  ·  저장하면 다음 실행에도 적용됩니다."
                : "색상을 #RRGGBB 형식으로 입력하세요.";
        }

        void Save(object sender, RoutedEventArgs e) => TrySave();

        bool TrySave()
        {
            if (!ColorsValid)
            {
                Status.Text = "색상을 #RRGGBB 형식으로 입력하세요.";
                return false;
            }
            try
            {
                store.Save(config);
                savedSnapshot = ConfigSaver.Snapshot(config);
                Status.Text = "저장 완료  ·  " + config.Game;
                Reload(null, null);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, store.FilePath + "\n" + ex.GetBaseException().Message +
                    "\n쓰기 가능한 폴더로 옮기거나 --documents 옵션으로 실행하세요.", "저장 실패");
                return false;
            }
        }

        void ChooseImage(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog {
                Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*" };
            if (dlg.ShowDialog(this) == true && ReadImage(dlg.FileName)) Apply();
        }

        bool ReadImage(string file)
        {
            try
            {
                using (var stream = File.OpenRead(file))
                {
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = stream;
                    img.EndInit();
                    img.Freeze();
                    picture = img;
                    config.Image = file;
                    return true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "이미지 읽기 실패");
                return false;
            }
        }

        void ResetImage(object sender, RoutedEventArgs e)
        {
            picture = null;
            config.Image = "";
            Apply();
        }

        void Buttons(int flags)
        {
            bool before = state.Visible;
            state.Buttons(flags);
            if (before != state.Visible) UpdateVisibility();
        }

        void UpdateVisibility()
        {
            overlay.Sight.Visibility = state.Visible ? Visibility.Visible : Visibility.Hidden;
            overlay.Adjust.Visibility = adjusting && state.Visible ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnKey(int key, bool down)
        {
            const int plus = 0xBB, minus = 0xBD;
            if (!down)
            {
                if (key == plus) plusDown = false;
                if (key == minus) minusDown = false;
                return;
            }
            if (target == null || (!adjusting && key != plus && key != minus)
                || GetForegroundWindow() != target.Handle) return;
            if (key == plus && !plusDown)
            {
                plusDown = true;
                state.Toggle();
                UpdateVisibility();
            }
            else if (key == minus && !minusDown)
            {
                minusDown = true;
                adjusting = !adjusting;
                UpdateVisibility();
            }
            else if (adjusting)
            {
                switch (key)
                {
                    case 0x25: config.OffsetX--; break;
                    case 0x26: config.OffsetY--; break;
                    case 0x27: config.OffsetX++; break;
                    case 0x28: config.OffsetY++; break;
                    case 'A': config.OffsetX -= 10; break;
                    case 'W': config.OffsetY -= 10; break;
                    case 'D': config.OffsetX += 10; break;
                    case 'S': config.OffsetY += 10; break;
                    default: return;
                }
                config.OffsetX = OverlayConfig.LimitOffset(config.OffsetX);
                config.OffsetY = OverlayConfig.LimitOffset(config.OffsetY);
                UpdateOffsets();
            }
        }

        void Recenter(object sender, RoutedEventArgs e)
        {
            config.OffsetX = config.OffsetY = 0;
            Apply();
        }

        void UpdateOffsets()
        {
            Offsets.Text = $"중앙 위치   X {config.OffsetX} px    Y {config.OffsetY} px";
            overlay.Help.Text = Offsets.Text + "    ·    방향키 1 px / WASD 10 px / - 종료";
            overlay.Sight.InvalidateVisual();
        }
    }
}
