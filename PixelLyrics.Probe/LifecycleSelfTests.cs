using System.IO;

namespace PixelLyrics.Probe;

internal static class LifecycleSelfTests
{
    internal static void Register(Action<string, Action> check)
    {
        static void Require(bool value) { if (!value) throw new InvalidOperationException(); }
        check("设备：缺失和多设备拒绝绑定，唯一设备稳定一秒后恢复", () =>
        {
            var screen = ScreenOutput.Waiting((_, _) => throw new Exception("不应写入"));
            Require(!screen.ObserveDevices([], TimeSpan.Zero));
            Require(!screen.ObserveDevices(["a", "b"], TimeSpan.Zero));
            Require(!screen.ObserveDevices(["a"], TimeSpan.Zero));
            Require(!screen.ObserveDevices(["a"], TimeSpan.FromMilliseconds(999)));
            Require(screen.ObserveDevices(["a"], TimeSpan.FromSeconds(1)));
            Require(!screen.ObserveDevices(["b"], TimeSpan.FromSeconds(2)));
            Require(screen.ObserveDevices(["b"], TimeSpan.FromSeconds(3)));
        });
        check("设备：连续写入失败进入退避重连，成功写入后清零失败计数", () =>
        {
            int writes = 0;
            bool shouldFail = true;
            var screen = ScreenOutput.Waiting((_, _) => { writes++; if (shouldFail) throw new IOException(); });
            screen.ObserveDevices(["a"], TimeSpan.Zero);
            Require(screen.ObserveDevices(["a"], TimeSpan.FromSeconds(1)));
            // 第 1 次失败：退避 1 秒
            Require(!screen.ShowClock(1, TimeSpan.FromSeconds(1)) && writes == 1);
            Require(!screen.ObserveDevices(["a"], TimeSpan.FromSeconds(1.5)));
            Require(!screen.ObserveDevices(["a"], TimeSpan.FromSeconds(2.1)));
            Require(screen.ObserveDevices(["a"], TimeSpan.FromSeconds(3.2)));
            // 第 2 次失败：退避 2 秒
            Require(!screen.ShowClock(1, TimeSpan.FromSeconds(3.2)) && writes == 2);
            Require(!screen.ObserveDevices(["a"], TimeSpan.FromSeconds(4.5)));
            Require(!screen.ObserveDevices(["a"], TimeSpan.FromSeconds(5.3)));
            Require(screen.ObserveDevices(["a"], TimeSpan.FromSeconds(6.4)));
            // 恢复成功后立即清零连续失败计数
            shouldFail = false;
            Require(screen.ShowClock(1, TimeSpan.FromSeconds(6.4)) && writes == 3);
            Require(screen.GetDiagnostics().ConsecutiveFailures == 0);
            // 拔插设备立即清零退避
            shouldFail = true;
            Require(!screen.ShowClock(1, TimeSpan.FromSeconds(7)));
            screen.ObserveDevices([], TimeSpan.FromSeconds(7.1));
            screen.ObserveDevices(["a"], TimeSpan.FromSeconds(7.2));
            Require(screen.ObserveDevices(["a"], TimeSpan.FromSeconds(8.3)));
        });
        check("设备：恢复后同一句歌词必须重发，连续静态歌词省略冗余布局包，回钟只发一个报告", () =>
        {
            var packets = new List<byte[]>();
            var screen = ScreenOutput.Waiting((_, packet) => packets.Add(packet));
            screen.ObserveDevices(["a"], TimeSpan.Zero);
            screen.ObserveDevices(["a"], TimeSpan.FromSeconds(1));
            screen.ShowLyric("test"); Require(packets.Count == 2);
            screen.ShowLyric("next line"); Require(packets.Count == 3); // 复用静态布局，不再重发 0xEF
            screen.ObserveDevices([], TimeSpan.FromSeconds(2));
            screen.ShowLyric("test"); Require(packets.Count == 3);
            screen.ObserveDevices(["a"], TimeSpan.FromSeconds(3));
            screen.ObserveDevices(["a"], TimeSpan.FromSeconds(4));
            screen.ShowLyric("test"); Require(packets.Count == 5);
            Require(screen.ShowClock(1) && packets.Count == 6 && screen.ClockRequested && !screen.HasDisplayableLyrics);
        });
        check("自适应分页：快节奏长句按行时长均分，慢句不超过上限", () =>
        {
            string longLine = new string('字', 24); // 48 units -> 2 pages at width 32
            // 行时长 2.4 秒 -> 每页 1.2 秒，在 1.3 秒时应切到第 2 页
            string p1 = LyricViewport.Frame(longLine, TimeSpan.FromMilliseconds(500), 32, 2800, TimeSpan.FromMilliseconds(2400));
            string p2 = LyricViewport.Frame(longLine, TimeSpan.FromMilliseconds(1300), 32, 2800, TimeSpan.FromMilliseconds(2400));
            Require(p1 != p2 && p1.Length == 16 && p2.Length == 8);
            // 固定模式忽略行时长，1.3 秒仍在第 1 页
            var fixedPlan = LyricDisplayPlan.Create(longLine, TimeSpan.FromMilliseconds(1300), false, 32, 2800, TimeSpan.FromMilliseconds(2400), LyricPaginationMode.Fixed);
            Require(fixedPlan.Text == p1);
        });
        check("随歌配色引擎：中英文意象精准命中、未知歌名确定性唯一方案、单曲固定覆盖优先", () =>
        {
            var cake = SongThemeEngine.Resolve("Cake", "Melanie Martinez");
            Require(cake.Id == "sweet-pop" && cake.ScreenColorHex == "#FF6B9D" && cake.LightMode == 4 && !cake.Custom);
            var rock = SongThemeEngine.Resolve("倔强 (Live)", "五月天");
            Require(rock.Id == "rock-ignite" && rock.LightMode == 6);
            var sunny = SongThemeEngine.Resolve("晴天", "周杰伦");
            Require(sunny.Id == "ocean-breeze" && sunny.LightMode == 2);
            // 未命中关键词：同一首歌两次解析完全一致
            var u1 = SongThemeEngine.Resolve("普通编号曲目XYZ", "某歌手");
            var u2 = SongThemeEngine.Resolve("普通编号曲目XYZ", "某歌手");
            Require(u1.Id == u2.Id && u1.ScreenColorHex == u2.ScreenColorHex && u1.LightMode == u2.LightMode);
            // 单曲自定义覆盖优先
            var saved = new Dictionary<string, SavedSongTheme>
            {
                [SongThemeEngine.SongKey("Cake", "Melanie Martinez")] = new("custom", "我的专属", "#123456", "#123456", 3, 8)
            };
            var overridden = SongThemeEngine.Resolve("Cake", "Melanie Martinez", null, saved);
            Require(overridden.Custom && overridden.ScreenColorHex == "#123456" && overridden.LightMode == 3);
            var next = SongThemeEngine.NextPreset(cake.Id);
            Require(next.Id != cake.Id && next.Custom);
        });
        check("歌名模式：短歌名带歌手居中静态显示，超长自动平滑滚动", () =>
        {
            var packets = new List<byte[]>();
            var screen = ScreenOutput.Waiting((_, packet) => packets.Add(packet));
            screen.ObserveDevices(["a"], TimeSpan.Zero);
            screen.ObserveDevices(["a"], TimeSpan.FromSeconds(1));
            screen.DisplayWidthUnits = 32;
            screen.ShowTitle("晴天", "周杰伦", allowScroll: true, trackKey: "k1");
            Require(screen.ActiveMode == "title" && screen.CurrentTextEffect == "static" && screen.CurrentFrameText == "晴天 - 周杰伦" && packets.Count == 2);
            screen.ShowTitle("这是一首名字非常非常长的歌", "同样名字很长的歌手", allowScroll: true, trackKey: "k2");
            Require(screen.CurrentTextEffect == "scroll" && packets.Count == 4);
            screen.ShowTitle("这是一首名字非常非常长的歌", "同样名字很长的歌手", allowScroll: false, trackKey: "k3");
            Require(screen.CurrentTextEffect == "static" && packets.Count == 6);
        });
        check("时间线容错：播放超过5秒持续外推、微小负偏差钳制、暂停长期保持位置", () =>
        {
            var song = new PixelLyrics.Core.SongIdentity("Song", "Artist", "Album", TimeSpan.FromSeconds(240));
            long nowTs = System.Diagnostics.Stopwatch.GetTimestamp();
            // 超过 5 秒（例如 25 秒未刷新时间戳）仍正常外推
            var playing = new MediaSnapshot(song, TimeSpan.FromSeconds(10), TimeSpan.Zero, TimeSpan.FromSeconds(240),
                DateTimeOffset.UtcNow - TimeSpan.FromSeconds(25), Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                1.0, 1, true, TimeSpan.FromSeconds(25), nowTs);
            var pos = playing.GetPosition();
            Require(pos is not null && Math.Abs(pos.Value.TotalSeconds - 35) < 0.5);
            // 微小负偏差（-0.5s）钳制为 0 不返空
            var skew = new MediaSnapshot(song, TimeSpan.FromSeconds(10), TimeSpan.Zero, TimeSpan.FromSeconds(240),
                DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(500), Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                1.0, 1, true, TimeSpan.FromMilliseconds(-500), nowTs);
            var skewPos = skew.GetPosition();
            Require(skewPos is not null && Math.Abs(skewPos.Value.TotalSeconds - 10) < 0.5);
            // 暂停 120 秒依然保持原位置不返空
            var paused = new MediaSnapshot(song, TimeSpan.FromSeconds(42), TimeSpan.Zero, TimeSpan.FromSeconds(240),
                DateTimeOffset.UtcNow - TimeSpan.FromSeconds(120), Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused,
                1.0, 1, true, TimeSpan.FromSeconds(120), nowTs);
            Require(paused.GetPosition() == TimeSpan.FromSeconds(42));
        });
        check("生命周期：暂停立即拒绝请求结果，停止后恢复不重新启动", () =>
        {
            var session = new DesktopSession();
            var track = new TrackVersion(session.Latest.RunId, 1, "song", 1);
            session.Update(s => s with { Track = track, Settled = true });
            var attempt = session.BeginAttempt(track); Require(session.CanApply(attempt));
            session.Lifecycle.Pause(); Require(!session.CanApply(attempt));
            Require(session.BeginAttempt(track) is null);
            session.Stop(); session.Lifecycle.Resume();
            Require(!session.CanApply(attempt) && session.Latest.Stopping);
        });
        check("生命周期：通知唤醒长轮询，关机确认不等待界面线程", () =>
        {
            var lifecycle = new RunLifecycle();
            var waiting = lifecycle.WaitAsync(30000, default);
            lifecycle.DeviceChanged(); Require(waiting.Wait(1000));
            var shutdown = Task.Run(lifecycle.EndSession);
            Require(SpinWait.SpinUntil(() => lifecycle.IsPaused, 1000));
            lifecycle.Acknowledge(); Require(shutdown.Wait(1000));
            int revision = lifecycle.Revision;
            lifecycle.Resume(); Require(!lifecycle.IsPaused && lifecycle.Revision > revision);
        });
        check("自动运行：仅首次加载或保存开启时启动，普通保存和重新加载不重启", () =>
        {
            Require(RunLifecycle.ShouldAutoStart(true, false, false, true, true));
            Require(RunLifecycle.ShouldAutoStart(false, true, false, true, true));
            Require(!RunLifecycle.ShouldAutoStart(false, true, true, true, true));
            Require(!RunLifecycle.ShouldAutoStart(false, false, false, true, true));
            Require(!RunLifecycle.ShouldAutoStart(false, true, true, false, true));
            Require(!RunLifecycle.ShouldAutoStart(true, false, false, true, false));
        });
        check("配置：旧配置默认关闭自动运行，新授权往返保存且保留歌曲绑定", () =>
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                File.WriteAllText(path, "{}"); Require(!ProbeSettings.Load(path).AutoRun);
                var settings = ProbeSettings.Load(path); settings.AutoRun = true;
                settings.Bindings[new string('A', 64)] = new("mid"); settings.NetEaseBindings[new string('A', 64)] = "123";
                settings.Save(path);
                var loaded = ProbeSettings.Load(path);
                Require(loaded.AutoRun && loaded.Bindings[new string('A', 64)].Mid == "mid" && loaded.NetEaseBindings[new string('A', 64)] == "123");
                File.WriteAllText(path, "{\"AutoRun\":\"yes\"}");
                try { ProbeSettings.Load(path); throw new Exception(); } catch (InvalidDataException) { }
            }
            finally { File.Delete(path); }
        });
    }
}
