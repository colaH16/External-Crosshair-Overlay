using System;
using System.IO;
using System.Linq;
using External_Crosshair_Overlay;
using External_Crosshair_Overlay.Config;

class Checks
{
    static int count;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
        count++;
    }

    // AC-049. Every source value differs from its default, so reflection
    // can check each copied field alone and fails if a new property is not handled.
    static void CopyAppearance()
    {
        var source = new SightStyle
        {
            Reach = Reach.Game, Thickness = 3, Length = 31, Gap = 7, DotSize = 9,
            ShowDot = false, Shape = DotShape.Ring, RingThickness = 4, DotAntialias = false,
            ShowLeftArm = false, ShowRightArm = false, ShowTopArm = false, ShowBottomArm = false,
            ShowLineOutline = false, ShowDotOutline = false,
            OutlineThickness = 5, DotOutlineThickness = 6,
            Color = "#ABCDEF", DotColor = "#12ABCD", OutlineColor = "#FEDCBA", DotOutlineColor = "#34CDEF",
            LinkDotColors = true,
            LineOpacity = 0.123, LineOutlineOpacity = 0, DotOpacity = 0.456, DotOutlineOpacity = 1,
            Image = "source.png", ImageScale = 3, ImageOpacity = 0.2
        };
        var delays = new[] { 10, 200, 30, 40, 50 };
        var target = new OverlayConfig
        {
            Game = "Target", OffsetX = 11, OffsetY = -12, HideWhenUnfocused = true,
            RightAction = InputAction.HoldAlternate, AlternateDelayMs = delays
        };
        target.EnableAlternate();
        target.Alternate.Image = "hidden.png";
        target.Alternate.ImageScale = 2;
        target.Alternate.ImageOpacity = 0.55;
        var alternate = target.Alternate;
        var shortcuts = target.Shortcuts;
        var defaults = new SightStyle();

        Check(!alternate.HasSameAppearance(source) && !source.HasSameAppearance(null),
            "different and null appearances");
        alternate.CopyFrom(source);
        Check(alternate.HasSameAppearance(source) && source.HasSameAppearance(alternate),
            "copied appearance is equal despite different images");

        var ignored = new[] { "LegacyOutline", "LegacyOpacity", "Image", "ImageScale", "ImageOpacity" };
        foreach (var p in typeof(SightStyle).GetProperties()
            .Where(x => x.CanWrite && !ignored.Contains(x.Name)))
        {
            object value = p.GetValue(source, null), other = p.GetValue(defaults, null);
            Check(!Equals(value, other) && Equals(value, p.GetValue(alternate, null)), "copies " + p.Name);
            var changed = source.Copy();
            p.SetValue(changed, other, null);
            Check(!source.HasSameAppearance(changed) && !changed.HasSameAppearance(source),
                "compares " + p.Name);
        }

        var variant = source.Copy();
        variant.Color = variant.Color.ToLowerInvariant();
        variant.DotColor = variant.DotColor.ToLowerInvariant();
        variant.OutlineColor = variant.OutlineColor.ToLowerInvariant();
        variant.DotOutlineColor = variant.DotOutlineColor.ToLowerInvariant();
        Check(source.HasSameAppearance(variant), "color case is ignored");
        variant.LineOpacity += 1e-12;
        Check(!source.HasSameAppearance(variant), "opacity comparison is exact");

        var automatic = source.Copy();
        automatic.DotAntialias = null;
        var smooth = source.Copy();
        smooth.DotAntialias = true;
        Check(automatic.EffectiveAA == smooth.EffectiveAA && !automatic.HasSameAppearance(smooth),
            "automatic AA differs from explicit AA");

        Check(alternate.Image == "hidden.png" && alternate.ImageScale == 2 && alternate.ImageOpacity == 0.55,
            "target image settings are preserved");
        Check(ReferenceEquals(target.Alternate, alternate) && target.UseAlternate && !target.AlternateDormant &&
            target.Game == "Target" && target.OffsetX == 11 && target.OffsetY == -12 &&
            target.HideWhenUnfocused && target.RightAction == InputAction.HoldAlternate &&
            ReferenceEquals(target.AlternateDelayMs, delays) &&
            delays.SequenceEqual(new[] { 10, 200, 30, 40, 50 }) &&
            ReferenceEquals(target.Shortcuts, shortcuts), "profile state is untouched");
        Check(target.HasSameAppearance(defaults), "primary is untouched by an alternate copy");

        Check(alternate.EffectiveDotColor == "#ABCDEF" && alternate.EffectiveDotOutlineColor == "#FEDCBA",
            "linked dot follows the arms");
        alternate.LinkDotColors = false;
        Check(alternate.EffectiveDotColor == "#12ABCD" && alternate.EffectiveDotOutlineColor == "#34CDEF",
            "unlinking restores the copied dot colors");

        alternate.Length = 99;
        alternate.Color = "#000001";
        Check(source.LinkDotColors && source.Length == 31 && source.Color == "#ABCDEF" &&
            !alternate.HasSameAppearance(source), "copy is independent of its source");
    }

    // AC-046. Use explicit monotonic timestamps so boundary cases never depend on Sleep.
    static void CheckDelay()
    {
        var config = new OverlayConfig { RightAction = InputAction.HoldAlternate,
            MiddleAction = InputAction.ToggleAlternate, LeftAction = InputAction.ToggleAlternate,
            X1Action = InputAction.HoldAlternate, X2Action = InputAction.HoldHide };
        config.EnableAlternate();
        var input = new InputState(config);
        long start = 1234567, hz = System.Diagnostics.Stopwatch.Frequency;
        input.Buttons(4, start);
        Check(input.AlternateActive && input.NextEntry.Due == 0, "zero remains immediate");
        input.Buttons(8, start);
        config.AlternateDelayMs = new[] { 1000, 200, 400, 0, 800 };
        input.Buttons(4, start);
        long due = start + (hz * 200 + 999) / 1000;
        Check(input.IsPressed(1) && !input.AlternateActive && input.NextEntry.Due == due, "hold waits");
        // AC-023/046. A keyboard toggle does not release another physical button.
        var mixed = new InputState(config);
        mixed.Buttons(4, start);
        mixed.ToggleAlternate();
        Check(mixed.AlternateActive && mixed.IsPressed(1) && mixed.NextEntry.Due == due,
            "keyboard toggle preserves the pending hold");
        mixed.Advance(due);
        mixed.ToggleAlternate();
        Check(mixed.AlternateActive && !mixed.AlternateSelected, "matured hold survives keyboard toggle off");
        mixed.Buttons(8, due + 1);
        Check(!mixed.AlternateActive, "release after mixed toggle and hold");
        input.Buttons(4, start + 5);
        input.Advance(due - 1);
        Check(!input.AlternateActive && input.NextEntry.Due == due, "repeat does not extend deadline");
        input.Buttons(8, due - 1);
        input.Advance(due);
        Check(!input.AlternateActive && input.NextEntry.Due == 0, "release one tick before deadline");
        input.Buttons(4, start);
        input.Buttons(8, start + 5);
        input.Buttons(4, start + 10);
        input.Advance(due);
        Check(!input.AlternateActive && input.NextEntry.Due == due + 10, "no stale entry on re-press");
        input.Advance(due + 10);
        Check(input.AlternateActive && input.NextEntry.Due == 0, "hold reaches exact deadline");
        input.Buttons(8, due + 11);
        Check(!input.AlternateActive, "immediate hold exit");

        input.Buttons(16, start);
        input.Buttons(16, start + 1);
        input.Buttons(32, start + 2);
        long toggleDue = input.NextEntry.Due;
        Check(!input.AlternateActive && toggleDue > due, "toggle release and repeated down keep waiting");
        input.Buttons(16, toggleDue - 1);
        input.Advance(toggleDue);
        Check(!input.AlternateActive && input.NextEntry.Due == 0, "second click cancels");
        input.Buttons(32, toggleDue);
        input.Buttons(1, start);
        input.Buttons(2, start + 1);
        Check(input.NextEntry.Due == start + hz, "1000ms maximum");
        input.Advance(start + hz);
        Check(input.AlternateSelected && input.AlternateActive, "toggle matures after release");
        input.Buttons(16, start + hz + 1);
        Check(!input.AlternateActive && input.NextEntry.Due == 0, "any toggle exits immediately");
        input.Resume(0);
        input.Buttons(16, start);
        input.Buttons(4, start + 1);
        input.Buttons(32, start + 2);
        input.Buttons(8, start + 3);
        Check(input.NextEntry.Due == toggleDue, "release preserves other pending request");
        input.Buttons(1, start + 4);
        Check(input.NextEntry.Due == 0, "other toggle cancels same selection");
        input.Resume(0);
        input.Buttons(4, start);
        input.Buttons(64, start + 1);
        Check(input.AlternateActive, "second button with zero delay");
        input.Buttons(128, start + 2);
        Check(!input.AlternateActive && input.NextEntry.Due == due, "independent hold deadlines");
        input.Buttons(256, start + 3);
        Check(!input.Visible && !input.AlternateActive, "hide independent of delay");
        input.Advance(due);
        Check(input.AlternateActive && !input.Visible, "hidden entry stays hidden");
        input.Buttons(512, due + 1);
        Check(input.Visible && input.AlternateActive, "last hide released");
        input.Resume(0);
        input.Buttons(4, start);
        input.Buttons(16, start + 1);
        input.CancelEntries();
        input.Advance(start + hz);
        Check(!input.AlternateActive && input.NextEntry.Due == 0, "focus loss drops pending requests");
        input.SyncButtons(4, false);
        Check(!input.AlternateActive, "device change while away cannot restore cancelled hold");
        input.Resume(4 | 16);
        input.Buttons(16, start);
        Check(input.AlternateActive && !input.AlternateSelected && input.NextEntry.Due == 0, "held on return");
        input.Resume(0);
        input.Buttons(4, start);
        input.SyncButtons(0);
        input.Advance(due);
        Check(!input.AlternateActive, "device resync cancels pending hold");
        input.Buttons(4, start);
        input.FinishInput(start, start + 17);
        var stats = new LatencyStats();
        stats.RecordDelayed(input.NextEntry, due + 400, due + 411);
        Check(stats.Count == 1 && stats.LastDelayMs == 200 && stats.LastOvershoot == 400 &&
            stats.LastProcessing == 28 && stats.Measure(hz).Mean < 1, "exclude delay and timer overshoot");
        stats.Reset();
        Check(stats.Count == 0 && stats.LastDelayMs == 0, "clear delayed diagnostics");
    }

    static void CheckProfileTools()
    {
        // AC-035, AC-040
        var serializer = new System.Xml.Serialization.XmlSerializer(typeof(OverlayConfig));
        Func<OverlayConfig, string> xml = value =>
        {
            using (var output = new StringWriter())
            {
                serializer.Serialize(output, value);
                return output.ToString();
            }
        };
        Func<OverlayConfig, OverlayConfig> clone = value =>
        {
            using (var input = new StringReader(xml(value)))
                return (OverlayConfig)serializer.Deserialize(input);
        };

        var directory = Path.Combine(Path.GetTempPath(), "profile-tools-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var saver = new ConfigSaver(Path.Combine(directory, "checks.exe"), false);
            var fallback = new OverlayConfig { Game = "Default", Thickness = 7, OffsetX = 31 };
            var source = new OverlayConfig
            {
                Game = "Source.exe", Thickness = 9, Color = "#112233", OffsetX = 123, OffsetY = -45,
                Alternate = new SightStyle { Thickness = 11, Color = "#445566" }, UseAlternate = false,
                LeftAction = InputAction.ToggleHide, RightAction = InputAction.None,
                MiddleAction = InputAction.Adjust, X1Action = InputAction.HoldAlternate,
                X2Action = InputAction.ToggleAlternate, AlternateDelayMs = new[] { 1, 2, 3, 4, 5 },
                Shortcuts = new[] { new Shortcut('Q', InputAction.Left, 1) }, HideWhenUnfocused = true
            };
            var target = new OverlayConfig
            {
                Game = "Target.exe", Thickness = 3, OffsetX = 7, OffsetY = 8,
                Alternate = new SightStyle { Thickness = 5 }, UseAlternate = true,
                AlternateDelayMs = new[] { 10, 20, 30, 40, 50 }
            };
            saver.Save(fallback);
            saver.Save(source);
            Check(!saver.Games().Single().Enabled, "saving a new game does not enable detection");
            saver.SetDetection(source.Game, true);
            saver.Save(target);
            saver.SetDetection(target.Game, true);
            var fallbackBefore = xml(saver.Load("Default", true));
            var sourceBefore = xml(saver.Load("Source.exe", true));

            for (int mask = 0; mask <= (int)SettingSections.All; mask++)
            {
                var sections = (SettingSections)mask;
                var from = saver.Load("Source.exe", true);
                var to = saver.Load("Target.exe", true);
                var expected = clone(to);
                var values = clone(from);
                if ((sections & SettingSections.Primary) != 0) expected.CopyFrom(values);
                if ((sections & SettingSections.Alternate) != 0)
                {
                    expected.Alternate = values.Alternate;
                    expected.UseAlternate = values.UseAlternate;
                }
                if ((sections & SettingSections.Mouse) != 0)
                {
                    for (int i = 0; i < 5; i++) expected.SetMouseAction(i, values.MouseAction(i));
                    expected.AlternateDelayMs = values.AlternateDelayMs;
                }
                if ((sections & SettingSections.Keyboard) != 0) expected.Shortcuts = values.Shortcuts;
                if ((sections & SettingSections.Offset) != 0)
                {
                    expected.OffsetX = values.OffsetX;
                    expected.OffsetY = values.OffsetY;
                }

                to.ImportSettings(from, sections);
                bool exact = xml(to) == xml(expected) && xml(from) == sourceBefore;
                bool separate = !ReferenceEquals(to.Shortcuts, from.Shortcuts)
                    && !ReferenceEquals(to.Shortcuts[0], from.Shortcuts[0])
                    && !ReferenceEquals(to.Alternate, from.Alternate)
                    && !ReferenceEquals(to.AlternateDelayMs, from.AlternateDelayMs);

                var imported = xml(to);
                from.Thickness++;
                from.Alternate.Thickness++;
                from.AlternateDelayMs[0]++;
                from.Shortcuts[0].Key++;
                separate &= xml(to) == imported;
                var changedSource = xml(from);
                to.Thickness++;
                to.Alternate.Thickness++;
                to.AlternateDelayMs[0]++;
                to.Shortcuts[0].Key++;
                separate &= xml(from) == changedSource;

                saver.Save(to);
                bool preserved = xml(saver.Load("Default", true)) == fallbackBefore
                    && xml(saver.Load("Source.exe", true)) == sourceBefore;
                saver.Save(target);

                var absent = clone(source);
                absent.Alternate = null;
                absent.UseAlternate = true;
                var unchanged = clone(target);
                unchanged.ImportSettings(absent, sections & SettingSections.Alternate);
                bool skipped = xml(unchanged) == xml(target) && absent.Alternate == null;

                Check(exact && separate && preserved && skipped, "AC-035 AC-040 import mask " + mask);
            }

            var reset = clone(source);
            var resetExpected = clone(source);
            var factory = new OverlayConfig();
            for (int i = 0; i < 5; i++) resetExpected.SetMouseAction(i, factory.MouseAction(i));
            resetExpected.AlternateDelayMs = factory.AlternateDelayMs;
            resetExpected.Shortcuts = factory.Shortcuts;
            resetExpected.HideWhenUnfocused = factory.HideWhenUnfocused;
            reset.ResetInputSettings();
            Check(xml(reset) == xml(resetExpected), "AC-035 AC-040 reset input only");
            reset.Shortcuts[0].Key++;
            reset.ResetInputSettings();
            Check(xml(reset) == xml(resetExpected), "AC-035 AC-040 reset uses fresh factory shortcuts");

            saver.DeleteGame("Source.exe");
            var games = saver.SavedGames();
            Check(games.Length == 1 && games[0] == "Target.exe"
                && xml(saver.Load("Default", true)) == fallbackBefore,
                "AC-035 AC-040 delete only selected game");

            // AC-031, AC-039, AC-040. Detection can outlive custom settings.
            Check(saver.Games().Any(g => g.Game == "Source.exe" && g.Enabled && !g.HasProfile)
                && saver.Load("source.exe", true).Thickness == 7, "profile deletion retains detection");
            // AC-035/039. The source was deleted while a list was still open.
            Check(ConfigThrows<InvalidDataException>(() => saver.LoadImportSource("source.exe")) &&
                saver.LoadDetected("source.exe").Thickness == 7, "detection-only cannot impersonate import source");
            fallback.Thickness++;
            saver.Save(fallback);
            var inherited = saver.Load("SOURCE.exe", true);
            Check(inherited.Game == "SOURCE.exe" && inherited.Thickness == 8, "live default inheritance");
            saver.Save(inherited);
            saver.SetDetection("source.exe", false);
            inherited.Thickness++;
            saver.Save(inherited);
            Check(saver.Games().Any(g => !g.Enabled && g.HasProfile)
                && saver.Load("Source.exe", true).Thickness == 9, "manual profile survives detection off");
            Check(saver.LoadDetected("source.exe") == null && saver.LoadImportSource("SOURCE.exe").Thickness == 9,
                "saved profile cannot impersonate detection");
            saver.DeleteGame("source.exe");
            Check(saver.Games().Length == 1, "delete non-detected game");
            saver.SetDetection("New.exe", true);
            Check(saver.Load("New.exe", true).Thickness == 8 && saver.SavedGames().Length == 1, "detect without save");
            saver.SetDetection("New.exe", false);
            Check(saver.Games().Length == 1, "forget default-only registration");
            saver.Save(new OverlayConfig { Game = "new.exe" });
            saver.Save(new OverlayConfig { Game = "SOURCE.exe" });
            Check(saver.Games().Count(g => g.HasProfile && !g.Enabled) == 2,
                "disabled detection survives both deletion and default-only registration");

            var bytes = File.ReadAllBytes(saver.FilePath);
            foreach (var name in new[] { "Default", "default" })
            {
                bool rejected = false;
                try { saver.DeleteGame(name); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected && bytes.SequenceEqual(File.ReadAllBytes(saver.FilePath)),
                    "AC-035 AC-040 reject deleting " + name);
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    // AC-037, AC-038
    static bool ConfigThrows<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return true; }
        return false;
    }

    // AC-011/022/035/040. Legacy image values are local to each preset, including
    // disabled alternates. Only the visible shape is imported, copied or reset.
    static void CheckLegacyImageSettings(string root)
    {
        var store = new ConfigSaver(Path.Combine(root, "legacy-images.exe"), false);
        const string game = "Target.exe";
        string xml = "<ArrayOfOverlayConfig><OverlayConfig Game='Target.exe'>" +
            "<Image>primary.png</Image><ImageScale>7</ImageScale><ImageOpacity>1.25</ImageOpacity>" +
            "<Opacity>0.5</Opacity><Alternate><Thickness>11</Thickness><Image>alternate.png</Image>" +
            "<ImageScale>-2</ImageScale><Opacity>0.36</Opacity></Alternate></OverlayConfig></ArrayOfOverlayConfig>";
        File.WriteAllText(store.FilePath, xml);
        Func<OverlayConfig, bool> preserved = c => c.Image == "primary.png" && c.ImageScale == 7 &&
            c.ImageOpacity == 1.25 && c.Alternate != null && c.Alternate.Image == "alternate.png" &&
            c.Alternate.ImageScale == -2 && c.Alternate.ImageOpacity == .36;
        var target = store.Load(game, true);
        Check(!target.UseAlternate && target.HasAlternateStyle && target.LineOpacity == .5 &&
            preserved(target) && File.ReadAllText(store.FilePath) == xml, "read-only legacy image settings");
        target.EnableAlternate();
        Check(target.Alternate.Thickness == 11 && preserved(target), "disabled alternate is already initialized");

        var source = new OverlayConfig { Thickness = 5, Image = "source.png", ImageScale = 3, ImageOpacity = .2,
            UseAlternate = true, Alternate = new SightStyle { Thickness = 9, Image = "source-alt.png",
                ImageScale = 4, ImageOpacity = .7 } };
        target.ImportSettings(source, SettingSections.Primary | SettingSections.Alternate);
        Check(target.Thickness == 5 && target.Alternate.Thickness == 9 && preserved(target),
            "shape import retains both destination image settings");
        target.CopyFrom(new SightStyle());
        target.Alternate.CopyFrom(new SightStyle());
        Check(target.Thickness == 2 && target.Alternate.Thickness == 2 && preserved(target),
            "partial resets preserve image settings");
        target.OffsetX = 17;
        target.LeftAction = InputAction.ToggleHide;
        target.ImportSettings(source, SettingSections.Primary | SettingSections.Alternate);
        target.ResetAllStyles();
        store.Save(target);
        target = store.Load(game, true);
        Check(!target.UseAlternate && !target.HasAlternateStyle && target.Thickness == 2 &&
            target.OffsetX == 17 && target.LeftAction == InputAction.ToggleHide && preserved(target) &&
            target.Alternate.Thickness == 2, "full style reset keeps dormant image settings across reload");
        source.ImportSettings(target, SettingSections.Alternate);
        Check(source.UseAlternate && source.Alternate.Thickness == 9,
            "dormant alternate cannot overwrite an imported shape");
        target.Thickness = 13;
        target.EnableAlternate();
        Check(target.HasAlternateStyle && target.Style(true).Thickness == 13 && preserved(target),
            "first enable after full reset copies current shape but retains alternate image settings");
        target.Thickness = 7;
        store.Save(target);
        target = store.Load(game, true);
        Check(target.Alternate.Thickness == 13 && preserved(target) &&
            !File.ReadAllText(store.FilePath).Contains("AlternateDormant"), "first enable clears dormancy");
        target.ResetAllStyles();
        target.ImportSettings(source, SettingSections.Alternate);
        Check(target.HasAlternateStyle && target.Style(true).Thickness == 9 && preserved(target),
            "import into dormant alternate preserves destination metadata");

        var clean = new OverlayConfig();
        clean.ImportSettings(source, SettingSections.Primary | SettingSections.Alternate);
        Func<SightStyle, bool> empty = s => s.Image == "" && s.ImageScale == 1 && s.ImageOpacity == .85;
        Check(empty(clean) && empty(clean.Alternate), "import never introduces source image settings");
        clean.ResetAllStyles();
        Check(clean.Alternate == null && !clean.AlternateDormant, "no dormant alternate for default metadata");
        clean.Image = "primary-only.png";
        clean.EnableAlternate();
        Check(empty(clean.Alternate), "first alternate never inherits primary image settings");
        clean.Alternate.ImageOpacity = 0;
        clean.ResetAllStyles();
        Check(!clean.HasAlternateStyle && clean.Alternate != null && clean.Alternate.ImageOpacity == 0,
            "zero image opacity alone warrants preservation");
    }

    // AC-033/034/036. Simulate OS failures without changing permissions or filling a disk.
    static void CheckSaveFailures(string root)
    {
        var store = new ConfigSaver(Path.Combine(root, "save-errors.exe"), false);
        Func<Exception, string, bool> explains = (error, expected) =>
        {
            string text = ConfigSaver.SaveFailureMessage(store.FilePath, error);
            return text.Contains(store.FilePath) && text.Contains(expected) &&
                text.Contains(error.GetBaseException().Message) && !text.Contains("--documents");
        };
        const string permission = "\uAD8C\uD55C", busy = "\uC0AC\uC6A9 \uC911", disk = "\uB514\uC2A4\uD06C";
        Check(explains(new UnauthorizedAccessException("denied"), permission),
            "access error identifies the settings path and permissions");
        Check(explains(new IOException("sharing", unchecked((int)0x80070020)), busy) &&
            explains(new IOException("locked", unchecked((int)0x80070021)), busy),
            "sharing and lock errors recommend retrying");
        Check(explains(new IOException("full", unchecked((int)0x80070070)), disk) &&
            explains(new InvalidOperationException("wrapped", new IOException("full", unchecked((int)0x80070027))), disk),
            "disk full and wrapped handle disk full have storage guidance");
        Check(explains(new DirectoryNotFoundException("offline"), "\uACBD\uB85C") &&
            !ConfigSaver.SaveFailureMessage(store.FilePath, new IOException("other")).Contains(permission),
            "missing paths and unknown errors do not imply denied access");

        var draft = new OverlayConfig { Game = "Game.exe", Thickness = 17 };
        Func<string, string, bool> refused = (original, expected) =>
        {
            File.WriteAllText(store.FilePath, original);
            var bytes = File.ReadAllBytes(store.FilePath);
            try { store.SaveEditor(draft, true); }
            catch (InvalidOperationException error)
            {
                return explains(error, expected) && bytes.SequenceEqual(File.ReadAllBytes(store.FilePath)) &&
                    draft.Game == "Game.exe" && draft.Thickness == 17 && !store.HasBackup;
            }
            return false;
        };
        Check(refused("<ArrayOfOverlayConfig schemaVersion='2'/>", "\uBC84\uC804"),
            "unsupported version reported without replacing the original or draft");
        Check(refused("<ArrayOfOverlayConfig>", "\uD615\uC2DD"),
            "malformed XML reported without replacing the original or draft");
    }

    static void CheckRotation(string root)
    {
        var dir = Path.Combine(root, "rotation-" + Guid.NewGuid().ToString("N"));
        var s = new ConfigSaver(Path.Combine(dir, "t.exe"), false);
        var bak = s.FilePath + ".bak";
        const string newer = "<ArrayOfOverlayConfig schemaVersion=\"2\" />";
        const string backup = "\uBC31\uC5C5", version = "\uBC84\uC804", damaged = "\uC190\uC0C1",
            permission = "\uAD8C\uD55C", already = "\uC774\uBBF8", deleted = "\uC0AD\uC81C", restore = "\uBCF5\uC6D0";

        // Expected type, advice on the first line, full details below, settings file untouched.
        Func<Action, Type, string[], bool> refused = (action, type, words) =>
        {
            var before = File.Exists(s.FilePath) ? File.ReadAllBytes(s.FilePath) : null;
            Exception caught = null;
            try { action(); }
            catch (Exception error) { caught = error; }
            if (caught == null || !type.IsInstanceOfType(caught)) return false;
            var text = ConfigSaver.SaveFailureMessage(s.FilePath, caught);
            var lines = text.Split('\n');
            return words.All(x => lines[0].Contains(x)) && lines[1] == s.FilePath &&
                text.Contains(caught.GetBaseException().Message) &&
                (before == null ? !File.Exists(s.FilePath) : before.SequenceEqual(File.ReadAllBytes(s.FilePath))) &&
                Directory.GetFiles(dir, "*.tmp").Length == 0;
        };

        var c = s.Load("a.exe");
        Action save = () => s.Save(c);
        c.Thickness = 11;
        save();
        var first = File.ReadAllText(s.FilePath);
        c.Thickness = 12;
        save();
        Check(File.ReadAllText(bak) == first, "missing backup created normally");
        var second = File.ReadAllText(s.FilePath);
        c.Thickness = 13;
        save();
        Check(File.ReadAllText(bak) == second, "healthy backup rotated");

        c.Thickness = 14;
        File.WriteAllText(bak, newer);
        Check(refused(save, typeof(UnsupportedConfigVersionException), new[] { backup, version }) &&
            File.ReadAllText(bak) == newer, "newer backup not rotated away");
        foreach (var bad in new[] { "broken", "" })
        {
            File.WriteAllText(bak, bad);
            Check(refused(save, typeof(InvalidOperationException), new[] { backup, damaged }) &&
                File.ReadAllText(bak) == bad, "invalid backup not rotated away");
        }

        File.WriteAllText(bak, first);
        foreach (var share in new[] { FileShare.None, FileShare.ReadWrite })
        {
            using (new FileStream(bak, FileMode.Open, FileAccess.Read, share))
                Check(refused(save, typeof(IOException), new[] { backup, permission }), "open backup refused");
            Check(File.ReadAllText(bak) == first, "open backup preserved");
        }
        File.SetAttributes(bak, FileAttributes.ReadOnly);
        try
        {
            Check(refused(save, typeof(UnauthorizedAccessException), new[] { backup, permission }) &&
                File.ReadAllText(bak) == first, "read-only backup preserved");
        }
        finally { File.SetAttributes(bak, FileAttributes.Normal); }

        // File.Exists reports false here, although the path is occupied and cannot be opened.
        File.Delete(bak);
        Directory.CreateDirectory(bak);
        Check(!s.HasBackup && refused(save, typeof(UnauthorizedAccessException), new[] { backup, permission }) &&
            Directory.Exists(bak), "inaccessible backup is not treated as missing");
        Directory.Delete(bak);

        File.WriteAllText(bak, newer);
        s.SetBackup(false);
        save();
        Check(s.Load("a.exe").Thickness == 14 && File.ReadAllText(bak) == newer,
            "disabled backup neither checked nor replaced");
        Check(refused(() => s.SetBackup(true), typeof(UnsupportedConfigVersionException), new[] { backup, version }) &&
            !s.BackupEnabled && File.ReadAllText(bak) == newer, "enabling backup protects the existing one");

        File.WriteAllText(bak, first);
        File.WriteAllText(s.FilePath, "broken");
        s.RestoreBackup();
        Check(File.ReadAllText(s.FilePath) == first && File.ReadAllText(bak) == first &&
            File.ReadAllText(Directory.GetFiles(dir, "*.damaged").Single()) == "broken", "damaged recovery unchanged");

        Check(refused(() => s.SaveEditor(new OverlayConfig { Game = "A.EXE" }, true),
            typeof(InvalidOperationException), new[] { already }), "concurrently created profile explained");
        Check(refused(() => s.SaveEditor(new OverlayConfig { Game = "gone.exe" }, false),
            typeof(InvalidOperationException), new[] { deleted }), "externally deleted profile explained");
        Check(refused(() => s.DeleteGame("gone.exe"),
            typeof(InvalidOperationException), new[] { deleted }), "already deleted profile explained");
        Check(refused(() => { throw new IOException("exists", unchecked((int)0x800700B7)); },
            typeof(IOException), new[] { "\uD30C\uC77C\uC774 \uC0DD\uACBC" }), "concurrently created file explained");

        File.Delete(s.FilePath);
        Check(refused(save, typeof(InvalidOperationException), new[] { backup, restore }) &&
            File.ReadAllText(bak) == first, "backup-only state explains recovery");
    }

    static void ConfigRecovery(string root)
    {
        var s = new ConfigSaver(Path.Combine(root, "recovery-" + Guid.NewGuid().ToString("N"), "t.exe"), false);
        var bak = s.FilePath + ".bak";
        var c = s.Load("a.exe");
        c.Thickness = 11;
        s.Save(c);
        var first = File.ReadAllText(s.FilePath);
        Check(first.Contains("schemaVersion=\"1\"") && !s.HasBackup, "version written");

        c.Thickness = 12;
        s.Save(c);
        Check(s.HasBackup && File.ReadAllText(bak) == first, "backup on");
        s.SetBackup(false);
        c.Thickness = 13;
        s.Save(c);
        Check(!s.BackupEnabled && File.ReadAllText(bak) == first, "backup off");
        Check(ConfigThrows<InvalidOperationException>(s.RestoreBackup)
            && s.Load("a.exe").Thickness == 13, "healthy file protected");
        Check(ConfigThrows<InvalidOperationException>(() => s.DeleteGame("default")), "Default protected");

        File.WriteAllText(s.FilePath, "broken");
        Check(ConfigThrows<InvalidOperationException>(() => s.Save(c))
            && File.ReadAllText(s.FilePath) == "broken", "malformed preserved");
        s.RestoreBackup();
        Check(File.ReadAllText(s.FilePath) == first && s.HasBackup, "manual recovery");

        var newer = "<ArrayOfOverlayConfig schemaVersion=\"2\" />";
        File.WriteAllText(s.FilePath, newer);
        Check(ConfigThrows<UnsupportedConfigVersionException>(() => s.Load("a.exe"))
            && ConfigThrows<UnsupportedConfigVersionException>(() => s.Save(c))
            && ConfigThrows<UnsupportedConfigVersionException>(() => s.DeleteGame("a.exe"))
            && ConfigThrows<UnsupportedConfigVersionException>(s.RestoreBackup)
            && File.ReadAllText(s.FilePath) == newer, "newer file protected");

        File.WriteAllText(s.FilePath, "broken");
        File.WriteAllText(bak, newer);
        Check(ConfigThrows<UnsupportedConfigVersionException>(s.RestoreBackup)
            && File.ReadAllText(s.FilePath) == "broken", "newer backup refused");
        File.WriteAllText(bak, "broken backup");
        Check(ConfigThrows<InvalidOperationException>(s.RestoreBackup)
            && File.ReadAllText(s.FilePath) == "broken", "malformed backup refused");
        File.Delete(bak); // End the damaged-backup fixture before testing legacy migration.

        File.WriteAllText(s.FilePath, "<ArrayOfOverlayConfig><OverlayConfig Game='A.exe'/></ArrayOfOverlayConfig>");
        Check(s.Games().Single().Enabled, "old game automatically detected");
        s.Save(c);
        Check(s.Games().Single().Enabled, "old game detection retained after update");
        s.DeleteGame("A.EXE");
        Check(s.SavedGames().Length == 0 && s.Games().Single().Enabled, "legacy load and delete");
        s.SetDetection("a.exe", false);
        s.Save(c);
        Check(!s.Games().Single().Enabled && !File.ReadAllText(s.FilePath).Contains("<Detection"),
            "legacy detection removed permanently");

        // AC-039. The detection list is authoritative in the current format.
        var xml = "<ArrayOfOverlayConfig schemaVersion='1'><OverlayConfig Game='Manual.exe'/>" +
            "<OverlayConfig Game='Both.exe'/><Detection Game='Both.exe' Enabled='true'/>" +
            "<Detection Game='Auto.exe' Enabled='true'/></ArrayOfOverlayConfig>";
        File.WriteAllText(s.FilePath, xml);
        var rows = s.Games();
        Check(rows.Length == 3 && rows.Any(r => r.Game == "Manual.exe" && r.HasProfile && !r.Enabled)
            && rows.Any(r => r.Game == "Both.exe" && r.HasProfile && r.Enabled)
            && rows.Any(r => r.Game == "Auto.exe" && !r.HasProfile && r.Enabled)
            && !rows.Any(r => r.Game == "Neither.exe"), "four detection and profile combinations");
        // AC-031/039/040. Editor saves never create implicitly or change detection.
        var editorBefore = File.ReadAllText(s.FilePath);
        var editorDetection = string.Join("|", s.Games().Where(r => r.Enabled).Select(r => r.Game));
        var editorDraft = new OverlayConfig { Game = "Editor.exe", Thickness = 15 };
        Check(ConfigThrows<InvalidOperationException>(() => s.SaveEditor(editorDraft, false))
            && File.ReadAllText(s.FilePath) == editorBefore, "editor save cannot create implicitly");
        Check(s.LoadApplied("Editor.exe").Game == "Default"
            && s.LoadApplied("Editor.exe", true) == null
            && !s.SavedGames().Contains("Editor.exe")
            && File.ReadAllText(s.FilePath) == editorBefore, "applied load is read only");

        s.SaveEditor(new OverlayConfig { Game = "Default", Thickness = 14 }, false);
        var editorFallback = s.LoadApplied("Editor.exe");
        var detectedFallback = s.LoadApplied("Auto.exe", true);
        Check(editorFallback.Game == "Default" && editorFallback.Thickness == 14
            && detectedFallback.Game == "Default" && detectedFallback.Thickness == 14,
            "actual Default profile applied without override");
        Check(ConfigThrows<InvalidOperationException>(() =>
            s.SaveEditor(new OverlayConfig { Game = "Default", Thickness = 16 }, true))
            && s.LoadApplied("Default").Thickness == 14, "Default cannot be created as a game");

        s.SaveEditor(editorDraft, true);
        var editorCreated = s.LoadApplied("Editor.exe");
        Check(editorCreated.Game == "Editor.exe" && editorCreated.Thickness == 15
            && s.LoadApplied("Editor.exe", true) == null, "explicit creation without detection");
        Check(ConfigThrows<InvalidOperationException>(() =>
            s.SaveEditor(new OverlayConfig { Game = "EDITOR.EXE", Thickness = 16 }, true))
            && s.LoadApplied("Editor.exe").Thickness == 15, "creation cannot replace profile");

        editorDraft.Thickness = 17;
        s.SaveEditor(editorDraft, false);
        Check(s.LoadApplied("Editor.exe").Thickness == 17, "existing profile updated");

        s.DeleteGame("Editor.exe");
        var editorDeleted = File.ReadAllText(s.FilePath);
        Check(ConfigThrows<InvalidOperationException>(() => s.SaveEditor(editorDraft, false))
            && File.ReadAllText(s.FilePath) == editorDeleted
            && s.LoadApplied("Editor.exe").Game == "Default", "stale save cannot restore deleted profile");
        Check(string.Join("|", s.Games().Where(r => r.Enabled).Select(r => r.Game)) == editorDetection,
            "editor operations leave detection untouched");
        File.WriteAllText(s.FilePath, editorBefore);
        s.DeleteGame("Manual.exe");
        Check(!s.Games().Any(r => r.Game == "Manual.exe"), "deletion cannot register a game");
        s.Save(new OverlayConfig { Game = "Manual.exe" });
        var doc = new System.Xml.XmlDocument();
        doc.Load(s.FilePath);
        Check(doc.GetElementsByTagName("Detection").Count == 2 &&
            !s.Games().Single(r => r.Game == "Manual.exe").Enabled, "profile-only save leaves detection untouched");
    }

    // AC-021
    static void CheckShortcuts()
    {
        InputAction conflict;
        var b = new ShortcutBindings(null);
        Check(b.ToArray().Length == Shortcut.Defaults().Length, "null uses defaults");
        Check(new ShortcutBindings(new Shortcut[0]).ToArray().Length == 0, "empty stays unassigned");

        var dirty = new ShortcutBindings(new[] {
            null,
            new Shortcut('Q', InputAction.ToggleHide),
            new Shortcut('Q', InputAction.Adjust),
            new Shortcut('Q', InputAction.ToggleHide),
            new Shortcut('E', InputAction.HoldHide),
            new Shortcut('R', InputAction.Left, 8)
        });
        Check(dirty.ToArray().Length == 1 && dirty.Lookup('Q', 0) == InputAction.ToggleHide,
            "normalize drops null, duplicate and invalid entries");

        b = new ShortcutBindings(new Shortcut[0]);
        Check(b.TryAdd('K', 3, InputAction.ToggleAlternate, out conflict), "add combo");
        Check(b.Lookup('K', 3) == InputAction.ToggleAlternate
            && b.Lookup('K', 0) == InputAction.None
            && b.Lookup('K', 1) == InputAction.None
            && b.Lookup('K', 7) == InputAction.None, "modifiers match exactly");
        Check(!b.TryAdd('K', 3, InputAction.Adjust, out conflict)
            && conflict == InputAction.ToggleAlternate, "add conflict");
        Check(b.TryAdd('K', 3, InputAction.ToggleAlternate, out conflict)
            && b.ToArray().Length == 1, "same binding is not duplicated");

        Check(b.TryAdd('L', 0, InputAction.Left, out conflict), "add single key");
        Check(!b.TryReplace('K', 3, 'L', 0, out conflict) && conflict == InputAction.Left
            && b.Lookup('K', 3) == InputAction.ToggleAlternate, "replace conflict keeps old");
        Check(b.TryReplace('K', 3, 'M', 4, out conflict)
            && b.Lookup('K', 3) == InputAction.None
            && b.Lookup('M', 4) == InputAction.ToggleAlternate, "replace");
        Check(b.TryReplace('M', 4, 'M', 4, out conflict)
            && b.Lookup('M', 4) == InputAction.ToggleAlternate, "replace with itself");
        Check(b.Delete('M', 4) && !b.Delete('M', 4)
            && b.Lookup('M', 4) == InputAction.None, "delete");

        b = new ShortcutBindings(null);
        Check(b.Press(0xBB, 0) == InputAction.ToggleHide
            && b.Press(0xBB, 0) == InputAction.None, "toggle repeat suppressed");
        b.Release(0xBB);
        Check(b.Press(0xBB, 0) == InputAction.ToggleHide, "release rearms");
        Check(b.Press(0x25, 0) == InputAction.Left
            && b.Press(0x25, 0) == InputAction.Left, "movement repeats");
        b.ResetKeys();
        Check(b.Press(0xBD, 1) == InputAction.None
            && b.Press(0xBD, 0) == InputAction.None, "modifier change does not rearm");
    }

    // AC-026, AC-034. Only temporary directories, no user profile or desktop state.
    static void CheckLocationAndIdle(string root)
    {
        Check(!IdleTime.HideAfter(0, 100000) && !IdleTime.HideAfter(10, 9999)
            && IdleTime.HideAfter(10, 10000) && !IdleTime.HideAfter(10, 0), "idle boundary and return");
        Check(IdleTime.Elapsed(5u, uint.MaxValue - 4u) == 10u &&
            IdleTime.Elapsed(100u, 101u) == 0u, "idle tick wrap and future");
        Check(ConfigLocation.UseDocuments(true, LocationPreference.Portable, () => true, () => false),
            "explicit documents first");
        Check(!ConfigLocation.UseDocuments(false, LocationPreference.Portable, () => false, () => true)
            && ConfigLocation.UseDocuments(false, LocationPreference.Documents, () => true, () => false),
            "explicit selection retained");
        Check(!ConfigLocation.UseDocuments(false, LocationPreference.Auto, () => true, () => true)
            && ConfigLocation.UseDocuments(false, LocationPreference.Auto, () => false, () => true)
            && !ConfigLocation.UseDocuments(false, LocationPreference.Auto, () => false, () => false),
            "auto chooses portable then documents then new portable");
        // AC-030. Resolve the OS location only; never write to a real Documents folder.
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string exe = Path.Combine(root, "My Overlay.exe");
        if (string.IsNullOrEmpty(documents))
            Check(ConfigThrows<DirectoryNotFoundException>(() => new ConfigSaver(exe, true)),
                "missing documents does not silently switch to portable");
        else
            Check(new ConfigSaver(exe, true).FilePath == Path.Combine(documents, "CrosshairOverlay", "My Overlay.conf"),
                "use OS documents path and preserve executable name");
        var src = new ConfigSaver(Path.Combine(root, "source", "x.exe"), false);
        var dst = new ConfigSaver(Path.Combine(root, "destination", "x.exe"), false);
        src.Save(new OverlayConfig { Game = "Copy.exe", Thickness = 9 });
        var original = File.ReadAllBytes(src.FilePath);
        src.CopyTo(dst);
        Check(original.SequenceEqual(File.ReadAllBytes(src.FilePath)) &&
            original.SequenceEqual(File.ReadAllBytes(dst.FilePath)), "configuration copied once");
        Check(ConfigThrows<IOException>(() => src.CopyTo(dst)) &&
            original.SequenceEqual(File.ReadAllBytes(dst.FilePath)), "no overwrite");
        var empty = new ConfigSaver(Path.Combine(root, "empty.exe"), false);
        File.WriteAllText(src.FilePath, "broken");
        Check(ConfigThrows<InvalidOperationException>(() => src.CopyTo(empty))
            && !empty.HasData, "reject broken copy");
        File.WriteAllText(empty.FilePath + ".bak", "previous");
        Check(ConfigThrows<IOException>(() => dst.CopyTo(empty))
            && !File.Exists(empty.FilePath), "protect orphaned backup");
    }

    static void Main()
    {
        CheckShortcuts();
        CheckProfileTools();
        CheckDelay();
        CopyAppearance();
        var latency = new LatencyStats();
        Check(latency.Measure(1000) == null, "empty latency batch");
        latency.Record(20);
        latency.Record(1);
        var pair = latency.Measure(1000);
        Check(pair.P50 == 1 && pair.P99 == 20 && pair.Mean == 10.5 && pair.Max == 20, "nearest rank and mean");
        for (int slow = 100; slow <= 101; slow++)
        {
            latency.Reset();
            for (int i = 0; i < 100000; i++) latency.Record(i < slow ? 10001 : 10000);
            latency.Record(999999);
            var result = latency.Measure(10000000);
            Check(result.Count == 100000 && result.OverOne == slow && result.MeetsGoal == (slow == 100) &&
                result.P99 == 1 && result.P9999 > 1 && result.Max < 1.001 &&
                (result.P999 > 1) == (slow == 101), "unrounded p99.9 boundary " + slow);
        }
        latency.Reset();
        latency.Record(2);
        Check(!latency.Measure(1999).MeetsGoal && latency.Count == 1, "fractional tick threshold and reset");
        var c = new OverlayConfig();
        var parts = CrosshairLayout.Parts(c, 3440, 1440, 1720, 720).ToArray();
        Check(parts.Length == 5 && parts[4].X == 1718 && parts[4].Y == 718 && parts[4].Width == 4, "center dot");
        Check(parts[0].X == 0 && parts[0].Width == 1712 && parts[1].X + parts[1].Width == 3440, "horizontal reach");
        Check(parts[2].Y == 0 && parts[2].Height == 712 && parts[3].Y + parts[3].Height == 1440, "vertical reach");
        Check(c.ShowDot && !c.EffectiveAA && !c.DotAntialias.HasValue, "old square defaults");
        c.ShowDot = false;
        Check(CrosshairLayout.Parts(c, 3440, 1440, 1720, 720).SequenceEqual(parts.Take(4)), "dot switch keeps gap");
        c.ShowDot = true;
        var shape = new SightStyle { Shape = DotShape.Circle, DotSize = 4 };
        Check(shape.EffectiveAA && CrosshairLayout.DotSample(shape, 1.5, 1.5, 0) == CrosshairLayout.Ink.Arms &&
            CrosshairLayout.DotSample(shape, 1.25, 1.25, 0) == CrosshairLayout.Ink.Fill, "circle edge coverage");
        shape.Shape = DotShape.Diamond;
        Check(shape.EffectiveAA && CrosshairLayout.DotSample(shape, 1.25, 1.25, 1) == CrosshairLayout.Ink.Rim, "diamond");
        shape.Shape = DotShape.Ring;
        shape.DotSize = 10;
        shape.RingThickness = 2;
        Check(shape.EffectiveAA && CrosshairLayout.DotSample(shape, 2.9, 0, 3) == CrosshairLayout.Ink.Hole &&
            CrosshairLayout.DotSample(shape, 3.1, 0, 3) == CrosshairLayout.Ink.Fill &&
            CrosshairLayout.DotSample(shape, 6, 0, 3) == CrosshairLayout.Ink.Rim, "ring outside rim only");
        shape.DotAntialias = false;
        Check(!shape.Copy().EffectiveAA && shape.Copy().RingThickness == 2, "explicit AA priority in alternate");
        c.Thickness = 1;
        parts = CrosshairLayout.Parts(c, 3440, 1440, 1500, 501).ToArray();
        Check(parts[0].Width == 1492 && parts[1].Width == 1932 && parts[1].Height == 1, "off-center monitor");
        c.Reach = Reach.Fixed;
        c.Length = 47;
        c.Thickness = 3;
        c.DotSize = 0;
        parts = CrosshairLayout.Parts(c, 1280, 720, 640, 360).ToArray();
        Check(parts.Length == 4 && parts[0].Width == 47 && parts[3].Width == 3 && parts[3].Height == 47, "independent dimensions");
        c.Length = 10;
        parts = CrosshairLayout.Parts(c, 1280, 720, 640, 360).ToArray();
        Check(parts[0].Height == 3 && parts[0].Width == 10 && parts[1].X == 646, "no dot and fixed gap");

        // AC-013: every subset of arms keeps the same coordinates in every reach mode.
        bool armsMatch = true;
        foreach (Reach reach in Enum.GetValues(typeof(Reach)))
        {
            var options = new OverlayConfig { Reach = reach };
            var all = CrosshairLayout.Parts(options, 3440, 1440, 1579, 601).ToArray();
            for (int mask = 0; mask < 16; mask++)
            {
                options.ShowLeftArm = (mask & 1) != 0;
                options.ShowRightArm = (mask & 2) != 0;
                options.ShowTopArm = (mask & 4) != 0;
                options.ShowBottomArm = (mask & 8) != 0;
                var expected = all.Where((part, index) => part.IsDot || (mask & (1 << index)) != 0);
                armsMatch &= CrosshairLayout.Parts(options, 3440, 1440, 1579, 601).SequenceEqual(expected);
            }
        }
        Check(armsMatch, "48 arm combinations across fixed, game and monitor reach");

        // AC-025, AC-027: map physical buttons in the destination profile.
        var focusProfile = new OverlayConfig { UseAlternate = true, RightAction = InputAction.HoldAlternate,
            X1Action = InputAction.ToggleHide, X2Action = InputAction.ToggleAlternate };
        var focusState = new InputState(focusProfile);
        focusState.Buttons(64 | 256);
        Check(!focusState.Visible && focusState.AlternateActive, "both toggles active");
        focusState.Resume(64 | 256);
        focusState.Buttons(64 | 256);
        Check(focusState.Visible && !focusState.AlternateActive, "return resets toggles and ignores repeat");
        focusState.Buttons(128 | 512);
        focusState.Buttons(64 | 256);
        Check(!focusState.Visible && focusState.AlternateActive, "fresh edge required after focus");
        focusState.Resume(4);
        Check(focusState.Visible && focusState.AlternateActive, "button pressed while away");
        focusState.Resume(0);
        Check(focusState.Visible && !focusState.AlternateActive, "released outside");
        focusProfile.RightAction = InputAction.HoldHide;
        focusState.Resume(4);
        Check(!focusState.Visible && !focusState.AlternateActive, "new profile maps held button");
        focusState.SyncButtons(0);
        Check(focusState.Visible, "unplug clears stale hold");

        var state = new InputState();
        state.Buttons(4);
        Check(!state.Visible, "right down");
        state.Buttons(256);
        state.Buttons(8);
        Check(!state.Visible, "right up while X2 held");
        state.Buttons(512);
        Check(state.Visible, "last button up");
        state.Buttons(64);
        state.Toggle();
        state.Buttons(128);
        Check(!state.Visible, "manual hide persists");
        state.Toggle();
        Check(state.Visible, "manual show");
        state.Buttons(4 | 64 | 256);
        state.Buttons(128 | 512);
        Check(!state.Visible, "right remains held");
        state.Buttons(8);
        Check(state.Visible, "clear all");
        state.HideOnRightClick = false;
        state.Buttons(4);
        Check(state.Visible, "ignore right hold when unchecked");
        state.Buttons(64);
        Check(!state.Visible, "side button still hides");
        state.Buttons(128);
        Check(state.Visible, "side release while ignoring right");
        state.HideOnRightClick = true;
        Check(!state.Visible, "enable mid-hold");
        state.HideOnRightClick = false;
        Check(state.Visible, "disable mid-hold");
        state.Toggle();
        state.Buttons(8);
        Check(!state.Visible, "ignored release respects manual hide");
        // AC-020, AC-023, AC-024: raw button down and up, repeated toggles and priority.
        var map = new OverlayConfig { LeftAction = InputAction.ToggleHide, RightAction = InputAction.HoldAlternate,
            MiddleAction = InputAction.ToggleAlternate, X1Action = InputAction.HoldHide, X2Action = InputAction.None };
        map.EnableAlternate();
        var mixed = new InputState(map);
        mixed.Buttons(4);
        Check(mixed.AlternateActive && mixed.Visible, "right hold alternate");
        mixed.Buttons(64 | 256);
        Check(!mixed.Visible, "side hide overrides alternate");
        mixed.Buttons(128 | 512);
        Check(mixed.Visible && mixed.AlternateActive, "side release returns to alternate");
        mixed.Buttons(8);
        Check(mixed.Visible && !mixed.AlternateActive, "right release returns primary");
        mixed.Buttons(1); mixed.Buttons(1); mixed.Buttons(2);
        Check(!mixed.Visible, "left toggles only once per press");
        mixed.Buttons(1); mixed.Buttons(2);
        mixed.Buttons(16); mixed.Buttons(32);
        Check(mixed.Visible && mixed.AlternateActive, "wheel toggles alternate");
        mixed.Buttons(16); mixed.Buttons(32);
        Check(!mixed.AlternateActive, "wheel toggles primary");
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CheckLegacyImageSettings(root);
            CheckSaveFailures(root);
            CheckRotation(root);
            ConfigRecovery(root);
            CheckLocationAndIdle(root);
            // AC-041/042. No registry, login or real tray access in tests.
            string prefs = Path.Combine(root, "options.xml");
            var options = AppPreferences.Load(prefs);
            Check(!options.StartInTray && options.MinimizeToTray && options.CloseToTray &&
                !File.Exists(prefs), "tray defaults with no startup writes");
            Check(options.IdleSeconds == 0 && options.Location == LocationPreference.Auto, "idle and location defaults");
            options.IdleSeconds = 120;
            options.Location = LocationPreference.Documents;
            options.StartInTray = true;
            options.CloseToTray = false;
            options.MinimizeToTray = false;
            options.Save(prefs);
            var readPrefs = AppPreferences.Load(prefs);
            Check(readPrefs.IdleSeconds == 120 && readPrefs.Location == LocationPreference.Documents, "idle and location roundtrip");
            Check(readPrefs.StartInTray && !readPrefs.MinimizeToTray && !readPrefs.CloseToTray, "tray options roundtrip");
            using (File.Open(prefs, FileMode.Open, FileAccess.Read, FileShare.None))
                Check(ConfigThrows<IOException>(() => AppPreferences.Load(prefs)), "locked preferences do not fall back");
            File.WriteAllText(prefs, "<broken>");
            Check(ConfigThrows<InvalidOperationException>(() => AppPreferences.Load(prefs)) &&
                ConfigThrows<InvalidOperationException>(() => options.Save(prefs)) &&
                File.ReadAllText(prefs) == "<broken>", "malformed preferences stay intact");
            File.WriteAllText(prefs, "<AppPreferences/> <!--ok--> <extra/>");
            bool refusedTrailing = false;
            try { options.Save(prefs); }
            catch (System.Xml.XmlException) { refusedTrailing = true; }
            catch (InvalidOperationException) { refusedTrailing = true; }
            Check(refusedTrailing && File.ReadAllText(prefs).Contains("<extra/>"), "reject data after preferences");
            int recoveryPrompts = 0;
            Check(AppPreferences.RecoveryLocation(true, () => { recoveryPrompts++; return null; }) ==
                LocationPreference.Documents && recoveryPrompts == 0, "explicit documents bypasses prompt");
            Check(AppPreferences.RecoveryLocation(false, () => LocationPreference.Portable) == LocationPreference.Portable &&
                AppPreferences.RecoveryLocation(false, () => LocationPreference.Documents) == LocationPreference.Documents &&
                AppPreferences.RecoveryLocation(false, () => null) == null, "session location or cancel");
            File.WriteAllText(prefs, "<AppPreferences Version='2'/>");
            Check(ConfigThrows<InvalidDataException>(() => options.Save(prefs)) &&
                File.ReadAllText(prefs).Contains("Version='2'"), "keep newer preferences");
            // AC-021: an explicitly unassigned keyboard stays empty after a restart.
            var hotkeys = new ConfigSaver(Path.Combine(root, "hotkeys.exe"), false);
            hotkeys.Save(new OverlayConfig { Game = "test.exe", Shortcuts = new Shortcut[0] });
            Check(hotkeys.Load("test.exe").Shortcuts.Length == 0, "all shortcuts removed");
            var reloadKeys = new[] { new Shortcut(75, InputAction.Adjust, 5) };
            hotkeys.Save(new OverlayConfig { Game = "test.exe", Shortcuts = reloadKeys });
            var keyMap = new ShortcutBindings(hotkeys.Load("test.exe").Shortcuts);
            keyMap.SyncHeld(reloadKeys, k => true);
            Check(keyMap.Press(75, 5) == InputAction.None, "held shortcut ignored on return");
            keyMap.Release(75);
            Check(keyMap.Press(75, 5) == InputAction.Adjust, "shortcut modifier roundtrip");
            // AC-011, AC-014, AC-032: preserve all styles, including disabled alternates.
            var m = new ConfigSaver(Path.Combine(root, "migration.exe"), false);
            string xml = "<ArrayOfOverlayConfig><OverlayConfig Game='Old.exe'><DotOpacity>0</DotOpacity>" +
                "<Opacity>0.73</Opacity><ImageOpacity>0.42</ImageOpacity><Alternate><Opacity>0.2</Opacity>" +
                "</Alternate></OverlayConfig><OverlayConfig Game='B.exe'><Opacity>0.32</Opacity>" +
                "</OverlayConfig></ArrayOfOverlayConfig>";
            File.WriteAllText(m.FilePath, xml);
            var migrated = m.Load("Old.exe");
            Check(File.ReadAllText(m.FilePath) == xml, "open is read only");
            Check(migrated.LineOpacity == .73 && migrated.LineOutlineOpacity == .73 &&
                migrated.DotOutlineOpacity == .73 && migrated.ImageOpacity == .42 &&
                migrated.DotOpacity == 0, "mixed legacy and explicit channels");
            migrated.LineOpacity = .8;
            m.Save(migrated);
            var back = m.Load("Old.exe");
            Check(!File.ReadAllText(m.FilePath).Contains("<Opacity>") && back.LineOpacity == .8 &&
                back.DotOpacity == 0 && back.ImageOpacity == .42 && back.DotOutlineOpacity == .73,
                "retire global opacity on first save");
            Check(!back.UseAlternate && back.Alternate.LineOpacity == .2 && back.Alternate.ImageOpacity == .2 &&
                m.Load("B.exe").DotOpacity == .32, "migrate inactive alternate and untouched profile");
            var fresh = new OverlayConfig();
            fresh.EnableAlternate();
            fresh.Alternate.LineOpacity = .25;
            Check(fresh.LineOpacity == .85 && fresh.Alternate.DotOpacity == .85 &&
                fresh.Alternate.LineOpacity == .25, "independent opacity defaults");

            var shapes = new ConfigSaver(Path.Combine(root, "Shapes.exe"), false);
            shapes.Save(new OverlayConfig { ShowDot = false, Alternate = shape });
            var savedShape = shapes.Load("Default");
            Check(!savedShape.ShowDot && !savedShape.DotAntialias.HasValue && savedShape.Alternate.Shape == DotShape.Ring &&
                savedShape.Alternate.DotAntialias == false && savedShape.Alternate.RingThickness == 2, "shape XML");
            var store = new ConfigSaver(Path.Combine(root, "My Overlay.exe"), false);
            Check(store.FilePath == Path.Combine(root, "My Overlay.conf"), "portable name");
            // AC-043: only actual saved profiles, never a synthesized fallback.
            Check(store.SavedGames().Length == 0, "new store has no saved games");
            // AC-010: the linked rendering pair must never replace the independent pair.
            var linked = new OverlayConfig { Game = "Linked.exe", LinkDotColors = true,
                Color = "#FF00FF", OutlineColor = "#003366", DotColor = "#000000", DotOutlineColor = "#AABBCC" };
            var testColors = new ConfigSaver(Path.Combine(root, "colors.exe"), false);
            testColors.Save(linked);
            var reopened = testColors.Load("Linked.exe", true);
            Check(reopened.LinkDotColors && reopened.EffectiveDotColor == "#FF00FF"
                && reopened.EffectiveDotOutlineColor == "#003366"
                && !testColors.Load("Other.exe").LinkDotColors, "persist linked colors per game");
            reopened.Color = "#333333";
            reopened.OutlineColor = "#444444";
            testColors.Save(reopened);
            reopened = testColors.Load("Linked.exe", true);
            Check(reopened.EffectiveDotColor == "#333333" && reopened.EffectiveDotOutlineColor == "#444444"
                && reopened.DotColor == "#000000" && reopened.DotOutlineColor == "#AABBCC"
                && !File.ReadAllText(testColors.FilePath).Contains("EffectiveDot"), "independent colors survive linked save");
            reopened.LinkDotColors = false;
            Check(reopened.EffectiveDotColor == "#000000" && reopened.EffectiveDotOutlineColor == "#AABBCC",
                "unlink restores both original colors");

            // AC-022: initialize the alternate exactly once and persist independent styles.
            var dual = new OverlayConfig { Game = "Dual.exe", DotSize = 6, Gap = 3, OffsetX = 11,
                ShowTopArm = false, LinkDotColors = true, DotColor = "#000000" };
            Check(!dual.UseAlternate && dual.Alternate == null, "single preset by default");
            dual.EnableAlternate();
            Check(dual.Alternate.DotSize == 6 && dual.Alternate.Gap == 3 && dual.Alternate.LinkDotColors &&
                !dual.Alternate.ShowTopArm && dual.Alternate.DotColor == "#000000", "first enable clones style");
            dual.Alternate.DotSize = 0;
            dual.Alternate.Gap = 19;
            dual.Gap = 4;
            testColors.Save(dual);
            dual = testColors.Load("Dual.exe");
            Check(dual.Style(false).Gap == 4 && dual.Style(false).DotSize == 6 &&
                dual.Style(true).Gap == 19 && dual.Style(true).DotSize == 0 &&
                dual.OffsetX == 11, "independent alternate round trip");
            // AC-020, AC-021: independent per-profile button and keyboard mappings.
            dual.RightAction = InputAction.ToggleAlternate;
            dual.LeftAction = InputAction.HoldAlternate;
            dual.MiddleAction = InputAction.ToggleHide;
            dual.X1Action = InputAction.None;
            dual.Shortcuts = new[] { new Shortcut(75, InputAction.HoldAlternate, 3) };
            testColors.Save(dual);
            var mapped = testColors.Load(dual.Game);
            mapped.AlternateDelayMs = new[] { 0, 200, 400, 800, 1000 };
            testColors.Save(mapped);
            Check(testColors.Load(dual.Game).AlternateDelayMs.SequenceEqual(mapped.AlternateDelayMs) &&
                testColors.Load("Elsewhere.exe").DelayMs(1) == 0, "per-game and per-button delays");
            var malformed = new OverlayConfig { AlternateDelayMs = new[] { -1, 2000, 250 } };
            malformed.Normalize();
            Check(malformed.AlternateDelayMs.SequenceEqual(new[] { 0, 1000, 250, 0, 0 }), "clamp and fill delays");
            Check(mapped.RightAction == InputAction.ToggleAlternate && mapped.LeftAction == InputAction.HoldAlternate &&
                mapped.MiddleAction == InputAction.ToggleHide && mapped.X1Action == InputAction.None &&
                mapped.X2Action == InputAction.HoldHide && mapped.Shortcuts.Length == 1 &&
                mapped.Shortcuts[0].Modifiers == 3, "button and shortcut round trip");
            mapped.Shortcuts = new Shortcut[0];
            testColors.Save(mapped);
            Check(testColors.Load(dual.Game).Shortcuts.Length == 0, "cleared keyboard shortcuts stay empty");
            File.WriteAllText(testColors.FilePath, "<ArrayOfOverlayConfig><OverlayConfig Game='Ordered.exe'>" +
                "<RightAction>ToggleAlternate</RightAction><HideOnRightClick>false</HideOnRightClick>" +
                "</OverlayConfig></ArrayOfOverlayConfig>");
            Check(testColors.Load("Ordered.exe").AlternateDelayMs.All(x => x == 0), "legacy delays default to zero");
            Check(testColors.Load("Ordered.exe").RightAction == InputAction.ToggleAlternate,
                "explicit mapping takes precedence over legacy XML order");
            var preset = store.Load("Default");
            preset.LineOpacity = .73;
            store.Save(preset);
            var pubg = store.Load("TslGame.exe");
            Check(pubg.LineOpacity == .73 && pubg.Game == "TslGame.exe", "fallback template");
            pubg.Color = "#1234EF";
            pubg.HideOnRightClick = false;
            pubg.ShowTopArm = pubg.ShowLeftArm = false;
            pubg.ShowLineOutline = pubg.ShowDotOutline = false;
            pubg.Thickness = 9;
            pubg.OutlineThickness = 3;
            pubg.DotOutlineThickness = 0;
            pubg.OutlineColor = "#AABBCC";
            pubg.DotColor = "#000000";
            pubg.DotOutlineColor = "#FFFFFF";
            pubg.DotSize = 0;
            pubg.Reach = Reach.Game;
            pubg.OffsetY = -13;
            store.Save(pubg);
            var loaded = store.Load("tslgame.EXE");
            // AC-013, AC-031: toggling a border never zeroes its thickness.
            Check(!loaded.ShowTopArm && !loaded.ShowLeftArm && loaded.ShowRightArm && loaded.ShowBottomArm
                && !loaded.ShowLineOutline && !loaded.ShowDotOutline && loaded.OutlineThickness == 3
                && store.Load("other.exe").ShowTopArm, "per-game component switches");
            Check(!loaded.HideOnRightClick && store.Load("other.exe").HideOnRightClick, "per-game right-click option");
            Check(loaded.Thickness == 9 && loaded.Reach == Reach.Game && loaded.Color == "#1234EF"
                && loaded.DotSize == 0 && loaded.OffsetY == -13, "round trip");
            Check(store.Load("other.exe").Thickness == 2, "separate game profiles");
            Check(loaded.OutlineThickness == 3 && loaded.DotOutlineThickness == 0 &&
                loaded.OutlineColor == "#AABBCC" && loaded.DotColor == "#000000" &&
                loaded.DotOutlineColor == "#FFFFFF", "independent colors and outline sizes");
            // AC-031, AC-043: edit one closed game without changing other profiles.
            var second = store.Load("Another.exe");
            second.Thickness = 11;
            store.Save(second);
            var closed = store.Load("tslgame.exe", true);
            closed.Thickness = 18;
            store.Save(closed);
            Check(store.SavedGames().SequenceEqual(new[] { "Another.exe", "tslgame.exe" })
                && store.Load("TslGame.exe", true).Thickness == 18
                && store.Load("Another.exe").Thickness == 11 && store.Load("Default").Thickness == 2,
                "sorted offline game edits preserve default and neighbors");
            bool missing = false;
            try { store.Load("deleted.exe", true); } catch (InvalidDataException) { missing = true; }
            Check(missing, "stale selection cannot open a fallback as a saved game");
            Check(!File.ReadAllText(store.FilePath).Contains("<Outline>"), "no stale outline switch");
            File.WriteAllText(store.FilePath, "<ArrayOfOverlayConfig>" +
                "<OverlayConfig Game='Default'><Outline>false</Outline><Color>#00ABCD</Color></OverlayConfig>" +
                "<OverlayConfig Game='Other.exe'><Outline>true</Outline><Color>#AA0099</Color></OverlayConfig>" +
                "</ArrayOfOverlayConfig>");
            var old = store.Load("Default");
            // AC-032: absent switches default on, while legacy zero widths stay invisible.
            Check(old.ShowTopArm && old.ShowBottomArm && old.ShowLeftArm && old.ShowRightArm &&
                old.ShowLineOutline && old.ShowDotOutline, "legacy component defaults");
            Check(old.Shortcuts.Length == 10 && old.Shortcuts[0].Key == 0xBB, "legacy hotkeys");
            Check(old.HideOnRightClick, "legacy right-click default");
            Check(old.DotColor == "#00ABCD" && old.OutlineThickness == 0 && old.DotOutlineThickness == 0,
                "legacy outlines off");
            // AC-010, AC-032: a missing dot fill inherits just once on load.
            old.Color = "#123456";
            Check(!old.LinkDotColors && old.DotColor == "#00ABCD", "legacy dot remains independent");
            old.DotColor = "#000000";
            store.Save(old);
            var other = store.Load("Other.exe");
            Check(other.DotColor == "#AA0099" && other.DotOutlineThickness == 1 && other.OutlineThickness == 1 &&
                other.OutlineColor == "#000000" && other.DotOutlineColor == "#000000", "legacy outlines on");
            old.DotOutlineThickness = 1000;
            old.OutlineThickness = -4;
            old.DotOutlineColor = "invalid";
            old.Normalize();
            Check(old.DotOutlineThickness == 12 && old.OutlineThickness == 0 && old.DotOutlineColor == "#000000",
                "normalize out of range values");
            File.WriteAllText(store.FilePath, "<ArrayOfOverlayConfig>" +
                "<OverlayConfig Game='Default'/><OverlayConfig Game='a.exe'/>" +
                "<OverlayConfig Game='A.EXE'/><OverlayConfig Game=' '/></ArrayOfOverlayConfig>");
            Check(store.SavedGames().SequenceEqual(new[] { "a.exe" }), "ignore duplicates and blank keys");
            File.WriteAllText(store.FilePath, "broken");
            bool rejected = false;
            try { store.Save(preset); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected && File.ReadAllText(store.FilePath) == "broken", "preserve malformed config");
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine(count + " checks passed");
    }
}
