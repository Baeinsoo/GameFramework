using GameFramework.Netcode;
using NUnit.Framework;

namespace GameFramework.Tests.Netcode
{
    public class NetworkQualityJudgeTests
    {
        //  정상 값: 핑 60 ms, 흔들림 5 ms, 스냅샷 평균 20 ms·최근 최대 25 ms.
        private const double Rtt = 0.060, Jitter = 0.005, SnapMax = 0.025, SnapAvg = 0.020;

        private static NetworkQualityJudge Started()
        {
            var j = new NetworkQualityJudge(NetworkQualityThresholds.Default);
            j.Begin(0);
            return j;
        }

        private static void Normal(NetworkQualityJudge j, double now) => j.Update(now, Rtt, Jitter, SnapMax, SnapAvg);

        [Test]
        public void OneTickLate_IsNotWarning()
        {
            var j = Started();
            j.OnTimingWindow(4, 1, 0, 0);
            Normal(j, 4);
            Assert.AreEqual(NetworkQualityLevel.None, j.Level);
        }

        [Test]
        public void TwoTicksLate_IsWarning_InputLate()
        {
            var j = Started();
            j.OnTimingWindow(4, 2, 0, 0);
            Normal(j, 4);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
            Assert.AreEqual(NetworkQualityCause.InputLate, j.Causes);
        }

        [Test]
        public void Prune3_IsCritical()
        {
            var j = Started();
            j.OnTimingWindow(4, -2, 3, 0);
            Normal(j, 4);
            Assert.AreEqual(NetworkQualityLevel.Critical, j.Level);
        }

        [Test]
        public void MaxD5_IsCritical()
        {
            var j = Started();
            j.OnTimingWindow(4, 5, 0, 0);
            Normal(j, 4);
            Assert.AreEqual(NetworkQualityLevel.Critical, j.Level);
        }

        [Test]
        public void SeqGap1_IsWarning()
        {
            var j = Started();
            j.OnTimingWindow(4, -2, 0, 1);
            Normal(j, 4);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
        }

        [Test]
        public void GracePeriod_IgnoresSignals()
        {
            var j = Started();
            j.OnTimingWindow(2, 9, 9, 9);
            j.Update(2.5, 0.5, 0.5, 0.5, SnapAvg);
            Assert.AreEqual(NetworkQualityLevel.None, j.Level);
            Normal(j, 3.5);
            Assert.AreEqual(NetworkQualityLevel.None, j.Level, "유예 중 받은 신호가 뒤에 살아나면 안 된다");
        }

        [Test]
        public void BeforeBegin_IgnoresSignals()
        {
            var j = new NetworkQualityJudge(NetworkQualityThresholds.Default);
            j.OnTimingWindow(10, 9, 9, 9);
            j.Update(10, 0.5, 0.5, 0.5, SnapAvg);
            Assert.AreEqual(NetworkQualityLevel.None, j.Level);
        }

        [Test]
        public void NoTimingWindows_StaysNone()
        {
            var j = Started();
            for (double t = 3; t < 13; t += 0.1)
            {
                Normal(j, t);
            }
            Assert.AreEqual(NetworkQualityLevel.None, j.Level);
        }

        [Test]
        public void QuietClock_CountsFromLastBadSignal_NotFromFrames()
        {
            var j = Started();
            j.OnTimingWindow(4, 2, 0, 0);
            for (double t = 4; t < 6.9; t += 0.016)
            {
                Normal(j, t);
                Assert.AreEqual(NetworkQualityLevel.Warning, j.Level, $"t={t}");
            }
            Normal(j, 7.01);
            Assert.AreEqual(NetworkQualityLevel.None, j.Level);
            Assert.AreEqual(NetworkQualityCause.None, j.Causes);
        }

        [Test]
        public void CriticalDropsToWarningThenNone()
        {
            var j = Started();
            j.OnTimingWindow(4, 5, 0, 0);
            j.OnTimingWindow(5, 2, 0, 0);
            Normal(j, 5);
            Assert.AreEqual(NetworkQualityLevel.Critical, j.Level);
            Normal(j, 7.01);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
            Normal(j, 9.9);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level, "심각이 끝난 7초부터 경고 3초");
            Normal(j, 10.01);
            Assert.AreEqual(NetworkQualityLevel.None, j.Level);
        }

        //  spec §3.2 "3초 조용해야 한 단계 내린다" — 심각 신호 하나만 와도 경고를 거쳐 내려간다.
        [Test]
        public void SingleCritical_StepsDownThroughWarning()
        {
            var j = Started();
            j.OnTimingWindow(4, 5, 0, 0);
            Normal(j, 4);
            Assert.AreEqual(NetworkQualityLevel.Critical, j.Level);
            Normal(j, 7.01);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
            Assert.AreEqual(NetworkQualityCause.InputLate, j.Causes);
            Normal(j, 10.01);
            Assert.AreEqual(NetworkQualityLevel.None, j.Level);
        }

        [Test]
        public void Incoming_Warning_And_Critical()
        {
            var j = Started();
            j.Update(4, Rtt, Jitter, 0.12, 0.02);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
            Assert.AreEqual(NetworkQualityCause.IncomingLate, j.Causes);
            j.Update(4.1, Rtt, Jitter, 0.26, 0.02);
            Assert.AreEqual(NetworkQualityLevel.Critical, j.Level);

            var k = Started();
            k.Update(4, Rtt, Jitter, 0.12, 0.05);   // 평균의 4배 미만
            Assert.AreEqual(NetworkQualityLevel.None, k.Level);
        }

        [Test]
        public void IncomingRule_SkipsWhenNoAverage()
        {
            var j = Started();
            j.Update(4, Rtt, Jitter, 0.5, 0);
            Assert.AreEqual(NetworkQualityLevel.None, j.Level);
        }

        [Test]
        public void HighPing_Warning_Critical()
        {
            var j = Started();
            j.Update(4, 0.16, Jitter, SnapMax, SnapAvg);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
            Assert.AreEqual(NetworkQualityCause.HighPing, j.Causes);
            j.Update(4.1, 0.26, Jitter, SnapMax, SnapAvg);
            Assert.AreEqual(NetworkQualityLevel.Critical, j.Level);
        }

        [Test]
        public void Jitter_Warning()
        {
            var j = Started();
            j.Update(4, Rtt, 0.041, SnapMax, SnapAvg);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
            Assert.AreEqual(NetworkQualityCause.PingJitter, j.Causes);
        }

        [Test]
        public void MultipleCauses_HighestWins()
        {
            var j = Started();
            j.OnTimingWindow(4, 5, 0, 0);
            j.Update(4, 0.16, Jitter, SnapMax, SnapAvg);
            Assert.AreEqual(NetworkQualityLevel.Critical, j.Level);
            Assert.AreEqual(NetworkQualityCause.HighPing | NetworkQualityCause.InputLate, j.Causes);
        }
    }
}
