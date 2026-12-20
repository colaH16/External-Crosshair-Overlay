using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public partial class ECO_MainGUI
    {
        readonly LatencyStats[] batches = {
            new LatencyStats(), new LatencyStats(), new LatencyStats(), new LatencyStats()
        };
        readonly LatencyStats trial = new LatencyStats();
        InputState testing;

        LatencyStats CurrentBatch => testing != null ? trial : batches[Math.Max(0, Condition.SelectedIndex)];

        void RefreshStats(object sender, RoutedEventArgs e)
        {
            if (StatsText == null) return;
            var batch = CurrentBatch;
            var result = batch.Measure(Stopwatch.Frequency);
            string label = testing == null ? "연결 창" : "미리보기";
            if (result == null)
            {
                StatsText.Text = label + "  ·  미측정  ·  표시가 바뀌는 입력 후 결과를 갱신하세요.";
                return;
            }
            string goal = result.MeetsGoal ? "1 ms 이내" : "1 ms 초과";
            string full = result.Count == LatencyStats.Capacity ? "  ·  수집 완료" : "";
            StatsText.Text = $"{label}  ·  {result.Count:N0}건  ·  1 ms 초과 {result.OverOne:N0}건  ·  p99.9 {goal}{full}\n" +
                $"평균 {result.Mean:F4}    p50 {result.P50:F4}    p99 {result.P99:F4}\n" +
                $"p99.9 {result.P999:F4}    p99.99 {result.P9999:F4}    최대 {result.Max:F4}";
            if (batch.LastDelayMs > 0)
            {
                double unit = 1000.0 / Stopwatch.Frequency;
                StatsText.Text += $"\n최근 지연 진입   설정 {batch.LastDelayMs} ms    만료 초과 {batch.LastOvershoot * unit:F3} ms" +
                    $"    처리 {batch.LastProcessing * unit:F4} ms";
            }
        }

        void ResetStats(object sender, RoutedEventArgs e)
        {
            CurrentBatch.Reset();
            RefreshStats(null, null);
        }

        void ToggleTest(object sender, RoutedEventArgs e)
        {
            SetTestMode(target == null && TestInput.IsChecked == true);
        }

        void LeaveInputTab(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource == Pages && testing != null && !InputTab.IsSelected) SetTestMode(false);
        }

        void SetTestMode(bool enable)
        {
            entryTimer.Stop();
            TestInput.IsEnabled = target == null;
            TestInput.IsChecked = enable;
            Condition.IsEnabled = !enable;
            testing = enable ? new InputState(config) : null;
            if (enable)
            {
                testing.Resume(RawInput.CurrentButtons());
                ShowTrial();
            }
            else
            {
                Preview.Visibility = Visibility.Visible;
                Preview.Apply(Editing, picture, true);
                PreviewTitle.Text = editingAlternate ? "미리보기  ·  보조" : "미리보기  ·  기본";
                TestStatus.Text = target == null ? "입력 시험을 켜고 마우스 버튼을 눌러 보세요." :
                    "연결 중입니다. 게임 없이 시험하려면 저장된 게임의 편집을 선택하세요.";
            }
            RefreshStats(null, null);
        }

        void ShowTrial(long? start = null, InputState.Entry? delayed = null)
        {
            bool alternate = testing.AlternateActive;
            Preview.Apply(config.Style(alternate), pictures[alternate ? 1 : 0], true);
            Preview.Visibility = testing.Visible ? Visibility.Visible : Visibility.Hidden;
            if (delayed.HasValue && start.HasValue) trial.RecordDelayed(delayed.Value, start.Value, Stopwatch.GetTimestamp());
            else if (start.HasValue) trial.Record(Stopwatch.GetTimestamp() - start.Value);
            PreviewTitle.Text = alternate ? "입력 시험  ·  보조" : "입력 시험  ·  기본";
            DescribeTrial();
        }

        void TrialButtons(int flags, long start)
        {
            bool visible = testing.Visible, alt = testing.AlternateActive;
            testing.Buttons(flags, start);
            ScheduleEntry(start);
            bool changed = visible != testing.Visible || (visible && alt != testing.AlternateActive);
            if (changed || alt != testing.AlternateActive) ShowTrial(changed ? (long?)start : null);
            else DescribeTrial();
        }

        void DescribeTrial()
        {
            string buttons = string.Join(", ", MouseNames.Where((_, i) => testing.IsPressed(i)));
            string reasons = (testing.Disabled ? " · 숨김 토글" : "") +
                (testing.Holding(InputAction.HoldHide) ? " · 숨김 홀드" : "");
            var next = testing.NextEntry;
            string wait = next.Due == 0 ? "" : $" · 보조 진입 대기 {next.Delay} ms";
            TestStatus.Text = (testing.AlternateActive ? "보조" : "기본") + wait +
                (testing.Visible ? " · 표시" : " · 숨김" + reasons) +
                "    누른 버튼  " + (buttons.Length == 0 ? "없음" : buttons);
        }
    }
}
