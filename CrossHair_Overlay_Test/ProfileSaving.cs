using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public partial class ECO_MainGUI
    {
        enum SaveReason { Direct, Switch, Tray, Exit }
        bool Common => SameGame("Default");
        bool Mismatch => target != null && !EditingOutput;
        bool NeedsConfirmation => !creating && (Common || (target != null && !SameGame(target.Game)));
        static string ProfileLabel(string game) =>
            string.Equals(game, "Default", StringComparison.OrdinalIgnoreCase) ? "공용 기본 설정" : game + " 전용";
        string SavingName => Common ? "공용 기본 설정" : config.Game + (creating ? " 새 전용 프로필" : " 전용 프로필");

        static SolidColorBrush Tone(byte red, byte green, byte blue)
        {
            var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
            brush.Freeze();
            return brush;
        }

        static readonly Brush Blue = Tone(54, 94, 140), Violet = Tone(84, 50, 171),
            Orange = Tone(170, 64, 15), Ink = Tone(32, 33, 57), Red = Tone(164, 33, 53);
        static readonly Brush BlueTint = Tone(232, 241, 251), VioletTint = Tone(243, 239, 255),
            OrangeTint = Tone(255, 240, 230);

        void UpdateProfileLabels()
        {
            ConnectedGame.Text = target?.Game ?? "연결된 게임 없음";
            AppliedProfile.Text = target == null ? "적용 중인 프로필 없음" : ProfileLabel(Output.Game);
            Profile.Text = creating ? config.Game + " 새 전용" : ProfileLabel(config.Game);
            EditApplied.Visibility = Mismatch ? Visibility.Visible : Visibility.Collapsed;
            SaveLabel.Text = SavingName + " 저장" + (NeedsConfirmation ? "…" : "");
            if (SaveProfile.IsEnabled) SaveProfile.ToolTip = SaveLabel.Text;

            bool system = SystemParameters.HighContrast;
            Brush accent = system ? SystemColors.WindowTextBrush : Mismatch ? Orange : Common ? Blue : Violet;
            if (system)
            {
                Background = SaveFailure.Background = SystemColors.WindowBrush;
                Foreground = SaveFailureTitle.Foreground = SaveFailureDetail.Foreground =
                    PathText.Foreground = SaveFailure.BorderBrush = SystemColors.WindowTextBrush;
            }
            ProfileStrip.Background = system ? SystemColors.WindowBrush : Brushes.White;
            ProfileStrip.SetValue(TextElement.ForegroundProperty, system ? SystemColors.WindowTextBrush : Ink);
            EditorCard.Background = system ? SystemColors.WindowBrush : Mismatch ? OrangeTint : Common ? BlueTint : VioletTint;
            EditorCard.BorderBrush = PreviewFrame.BorderBrush = SaveImpact.Foreground = accent;
            Profile.Foreground = system ? accent : Common ? Blue : accent;
            SaveProfile.Background = system ? SystemColors.HighlightBrush : accent;
            SaveProfile.Foreground = system ? SystemColors.HighlightTextBrush : Brushes.White;
            SaveImpact.Text = ImpactText();
            UpdateDraftStatus();
        }

        string ImpactText()
        {
            if (Mismatch) return (Common ? "공용 설정 편집 중" : "다른 게임 편집 중") +
                " · " + target.Game + "에는 적용되지 않습니다.";
            if (Common) return "전용 프로필이 없는 모든 게임에 적용됩니다.";
            return config.Game + "에만 적용됩니다.";
        }

        // Defer raw position-key updates and wait for the length binding to settle.
        bool draftQueued;
        void QueueDraftStatus()
        {
            if (loading || draftQueued) return;
            draftQueued = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                draftQueued = false;
                UpdateDraftStatus();
            }));
        }

        void UpdateDraftStatus()
        {
            if (loading || savedSnapshot == null) return;
            bool invalid = InvalidDelay || !ColorsValid || Validation.GetHasError(ArmText);
            DraftStatus.Foreground = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : invalid ? Red : Ink;
            DraftStatus.Text = invalid ? "입력 오류 · 저장되지 않은 변경 사항이 있습니다." : "저장되지 않은 변경 사항이 있습니다.";
            DraftStatus.Visibility = PendingLength || HasChanges ? Visibility.Visible : Visibility.Collapsed;
        }

        void FocusInvalidField()
        {
            int index = Array.IndexOf(invalidDelay, true);
            Pages.SelectedIndex = index >= 0 ? 1 : 0;
            FrameworkElement field = index >= 0 ? delayFields[index] : ArmText;
            if (index < 0 && !PendingLength)
            {
                var color = !LineFill.Valid ? LineFill : !LineEdge.Valid ? LineEdge :
                    !DotFill.Valid ? DotFill : DotEdge;
                field = color.Hex;
            }
            Dispatcher.BeginInvoke(new Action(() =>
            {
                field.BringIntoView();
                field.Focus();
            }));
        }

        void CommitLength()
        {
            if (!InvalidDelay && PendingLength)
                ArmText.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }

        bool CanLeaveProfile(SaveReason reason = SaveReason.Exit)
        {
            if (profileDialog) return false;
            CommitLength();
            if (!PendingLength && !HasChanges)
            {
                ClearSaveFailure();
                return true;
            }
            var choice = AskProfile(reason);
            if (choice == MessageBoxResult.No) return reason != SaveReason.Tray || RevertEdits();
            return choice == MessageBoxResult.Yes && TrySave(confirmed: true);
        }

        MessageBoxResult AskProfile(SaveReason reason)
        {
            if (profileDialog) return MessageBoxResult.Cancel;
            profileDialog = true;
            try
            {
                if (askBeforeLeaving != null) return askBeforeLeaving();
                bool direct = reason == SaveReason.Direct;
                string action = reason == SaveReason.Tray ? "닫기" : reason == SaveReason.Switch ? "전환" : "종료";
                string issue = ValidationIssue();
                string saving = SavingName;
                string title = direct ? "저장 프로필 확인" : action + " · 저장 프로필 확인";
                string question = issue != null ? "입력 오류가 있어 저장할 수 없습니다." :
                    !direct ? "변경 사항을 저장할까요?" :
                    Common ? "공용 기본 설정을 덮어쓸까요?" :
                    "다른 게임(" + config.Game + ")의 전용 프로필을 덮어쓸까요?";
                string impact = Common ? "전용 프로필이 없는 모든 게임에 적용됩니다." :
                    creating ? "저장하면 공용 기본 설정과 독립된 전용 프로필이 생깁니다." :
                    config.Game + "의 전용 프로필만 바뀝니다.";
                if (Mismatch)
                {
                    if (!Common)
                    {
                        Target row;
                        bool running = gameRows.TryGetValue(config.Game, out row) && row.Windows.Exists(w => w.Alive);
                        impact = (running ? "다른 게임의 전용 프로필입니다. " :
                            "현재 목록에 " + config.Game + "의 실행 중인 창이 없습니다. ") + impact;
                    }
                    impact += " 현재 연결된 " + target.Game + "에는 적용되지 않습니다.";
                }
                if (reason == SaveReason.Tray)
                    impact += "\n" + (target != null && EditingOutput ?
                        "저장하지 않고 닫으면 게임의 조준선도 편집 전으로 돌아갑니다." :
                        "저장하지 않고 닫으면 이번 변경만 사라집니다.") + " 앱은 트레이에 남습니다.";
                if (issue != null) impact = issue + "\n" + impact;
                string changes = ProfileChanges.Describe(ConfigSaver.RestoreSnapshot(savedSnapshot), config);
                string accept = issue != null ? "오류 수정하기" : direct ? saving + " 덮어쓰기" :
                    saving + " 저장 후 " + action;
                var prompt = new ProfilePrompt(title, question, ConnectedGame.Text, AppliedProfile.Text, saving,
                    impact, changes, accept, direct ? null : "저장하지 않고 " + action,
                    direct ? "취소" : "계속 편집", Common, Mismatch, issue != null) { Owner = this };
                prompt.ShowDialog();
                return prompt.Choice;
            }
            finally { profileDialog = false; }
        }
    }
}
