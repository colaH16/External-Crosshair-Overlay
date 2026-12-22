using System;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace External_Crosshair_Overlay
{
    // AC-048. Local scopes kernel objects to this Windows session. The SID and
    // explicit ACL isolate users, independently of executable and profile paths.
    internal sealed class SingleInstance : IDisposable
    {
        internal const string LoginArgument = "--login";
        readonly EventWaitHandle request;
        readonly string replyName;
        RegisteredWaitHandle listener;
        bool closed;
        int pending;

        SingleInstance(EventWaitHandle request, string replyName)
        {
            this.request = request;
            this.replyName = replyName;
        }

        internal static SingleInstance Start(string application, bool automatic, int timeoutMs)
        {
            SecurityIdentifier user;
            using (var identity = WindowsIdentity.GetCurrent()) user = identity.User;
            var security = new EventWaitHandleSecurity();
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new EventWaitHandleAccessRule(user, EventWaitHandleRights.FullControl,
                AccessControlType.Allow));
            string name = @"Local\" + application + "." + user.Value;

            // Atomic creation is the lock. A signal sent before Loaded stays
            // pending until the primary has a window and starts listening.
            bool first;
            var request = new EventWaitHandle(false, EventResetMode.AutoReset, name, out first, security);
            string replyName = name + ".Restored";
            if (first) return new SingleInstance(request, replyName);

            using (request)
            {
                if (automatic) return null;
                var timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < timeoutMs)
                {
                    // Only the creator can make a request. Each reply object
                    // lives for one round trip, so a late Set cannot acknowledge
                    // a subsequent launch or leak a success after timeout.
                    bool created;
                    using (var reply = new EventWaitHandle(false, EventResetMode.AutoReset, replyName,
                        out created, security))
                    {
                        if (created)
                        {
                            request.Set();
                            request.Dispose();
                            int remaining = Math.Max(0, timeoutMs - (int)timer.ElapsedMilliseconds);
                            if (reply.WaitOne(remaining)) return null;
                            break;
                        }
                    }
                    Thread.Sleep(20);
                }
                throw new TimeoutException();
            }
        }

        // Keep one registration for the lifetime of the window. On .NET Framework
        // even a fired one-shot registration can retain its SafeWaitHandle.
        internal void Listen(Action<Action> dispatch, Func<bool> restore)
        {
            listener = ThreadPool.RegisterWaitForSingleObject(request, (state, timedOut) =>
            {
                if (Interlocked.Exchange(ref pending, 1) != 0) return;
                dispatch(() =>
                {
                    Interlocked.Exchange(ref pending, 0);
                    if (closed) return;
                    try
                    {
                        using (var reply = EventWaitHandle.OpenExisting(replyName, EventWaitHandleRights.Modify))
                            if (restore()) reply.Set();
                    }
                    catch (WaitHandleCannotBeOpenedException) { } // requester timed out
                    catch (UnauthorizedAccessException) { }
                    catch (IOException) { }
                    catch (InvalidOperationException) { } // window already closing
                });
            }, null, Timeout.Infinite, false);
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            // A callback only posts to the dispatcher, so it never waits for the UI.
            if (listener != null)
                using (var done = new ManualResetEvent(false))
                    if (listener.Unregister(done)) done.WaitOne(1000);
            request.Dispose();
        }
    }

    public partial class ECO_MainGUI
    {
        internal bool RestoreExisting()
        {
            if (store == null || exitRequested || leaveApproved ||
                !IsWindowEnabled(new WindowInteropHelper(this).Handle)) return false;
            ShowFromTray();
            if (!IsVisible || WindowState == WindowState.Minimized) return false;

            // No path or command is accepted from another process. Show the
            // active path and instructions for all launches, even renamed EXEs.
            Status.Text = DocumentsArgument ? "문서 폴더 사용 중  ·  위치 변경은 종료 후 --documents 없이 실행하세요." :
                !StartupPanel.IsEnabled ? "현재 설정 위치 유지  ·  위치 변경은 종료 후 다시 실행하세요." :
                "현재 설정 위치 유지  ·  변경은 일반 → 게임 설정 파일 → 위치 적용";
            Status.ToolTip = store.FilePath + "\n" + Status.Text;
            return true;
        }
    }
}
