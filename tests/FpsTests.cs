using System;

namespace HaloDesk
{
    internal static class FpsTests
    {
        private const string Header = "Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped,TimeInSeconds,msInPresentAPI,msBetweenPresents,QPCTime";

        private static void Expect(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        private static string Row(int pid, int chain, int stamp)
        {
            return "Game, Special Edition.exe," + pid + ",0x" + chain + ",DXGI,1,0,0,1,0.01,16," + stamp;
        }

        internal static void Run()
        {
            var frames = new FpsFrames(78, 6000);
            frames.Accept(Header);
            frames.Accept("incomplete row");
            frames.Accept(Row(7, 1, 98100));
            frames.Accept(Row(7, 1, 98200));
            Expect(!frames.Read(98200).HasValue, "Wrong process must never produce FPS.");
            for (int i = 0; i <= 60; i++) {
                int stamp = 100000 + i * 100;
                frames.Accept(Row(78, 1, stamp));
                if (i % 4 == 0) frames.Accept(Row(78, 2, stamp));
                frames.Accept(Row(78, 1, stamp));
            }
            Expect(frames.Read(106000) == 60, "Use the busy swap chain, independent of CSV arrival time.");
            Expect(!frames.Read(120000).HasValue, "Paused apps must not retain their last FPS.");
            frames.Accept(Row(78, 1, 130000));
            Expect(!frames.Read(130000).HasValue, "The first frame after a pause cannot establish a rate.");
            frames.Accept(Row(78, 1, 130200));
            Expect(frames.Read(130200) == 30, "Sampling resumes on new frame timestamps.");
            frames.Accept(Row(78, 1, 130150));
            Expect(frames.Read(130200) == 30, "Out-of-order events do not distort FPS.");
            Console.WriteLine("PASS FPS target filtering, swap chain selection, stale and resumed frames.");
        }
    }
}
