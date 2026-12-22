using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using External_Crosshair_Overlay;

// AC-048. Run the built application's gate in independent console processes.
// Each run has its own namespace. No windows, real settings or login entries.
class InstanceSmoke
{
    static readonly Type Gate = typeof(App).Assembly.GetType("External_Crosshair_Overlay.SingleInstance", true);
    static readonly BlockingCollection<Action> Queue = new BlockingCollection<Action>();
    static int restores;

    static IDisposable Start(string name, bool automatic, int timeout)
    {
        return (IDisposable)Gate.GetMethod("Start", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { name, automatic, timeout });
    }

    static int Child(string name, string mode)
    {
        bool timeout = mode == "timeout";
        try
        {
            using (var owner = Start(name, mode == "login", timeout ? 500 : 10000))
            {
                if (timeout) throw new Exception("Expected timeout");
                if ((owner != null) != (mode == "restart")) throw new Exception("Wrong owner: " + mode);
            }
        }
        catch (TargetInvocationException ex)
        {
            if (!timeout || !(ex.InnerException is TimeoutException)) throw;
        }
        return 0;
    }

    static Process Launch(string name, string mode)
    {
        return Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, name + " " + mode)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    static void ExpectExit(Process child)
    {
        if (!child.WaitForExit(15000) || child.ExitCode != 0)
            throw new Exception("Failed child: " + child.StartInfo.Arguments);
    }

    static Action Pending()
    {
        Action action;
        if (!Queue.TryTake(out action, 8000)) throw new Exception("Missing request");
        return action;
    }

    static int Main(string[] args)
    {
        if (args.Length != 0) return Child(args[0], args[1]);

        string name = "InstanceSmoke." + Guid.NewGuid().ToString("N");
        using (var owner = Start(name, false, 10000))
        {
            if (owner == null) throw new Exception("No owner");
            using (var login = Launch(name, "login")) ExpectExit(login);

            Gate.GetMethod("Listen", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner,
                new object[] { new Action<Action>(Queue.Add), new Func<bool>(() => { restores++; return true; }) });
            Action unexpected;
            if (Queue.TryTake(out unexpected, 300)) throw new Exception("Login signalled UI");

            // A stalled UI cannot allow a second instance or leave a stale restore.
            using (var stalled = Launch(name, "timeout"))
            {
                Action late = Pending();
                ExpectExit(stalled);
                late();
                if (restores != 0) throw new Exception("Stale request");
            }

            using (var first = Launch(name, "manual"))
            using (var second = Launch(name, "manual"))
            {
                Action restore = Pending();
                if (first.HasExited || second.HasExited) throw new Exception("Premature success");
                restore();
                Pending()();
                ExpectExit(first);
                ExpectExit(second);
                if (restores != 2) throw new Exception("Missing restore");
            }
        }
        using (var restart = Launch(name, "restart")) ExpectExit(restart);
        Console.WriteLine("PASS AC-048 login, timeout, concurrent manual restore, restart");
        return 0;
    }
}
