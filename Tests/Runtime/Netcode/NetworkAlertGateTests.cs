using GameFramework.Netcode;
using NUnit.Framework;

namespace GameFramework.Tests.Netcode
{
    /// <summary>화면 경고 아이콘: 짧은 끊김 한 번에는 뜨지 않고, 되풀이되거나 길면 뜬다. 판정(Judge)을 통째로 돌려 본다.</summary>
    public class NetworkAlertGateTests
    {
        private const double Rtt = 0.060, Jitter = 0.005, SnapAvg = 0.020;

        private NetworkQualityJudge j;
        private double now;

        [SetUp]
        public void SetUp()
        {
            j = new NetworkQualityJudge(NetworkQualityThresholds.Default);
            j.Begin(0);
            now = 4;
        }

        private void Run(double seconds, double snapMax = 0.025, double rtt = Rtt, double jitter = Jitter)
        {
            for (double end = now + seconds; now < end; now += 0.016)
            {
                j.Update(now, rtt, jitter, snapMax, SnapAvg);
            }
        }

        //  서버 소식이 gap초 끊겼다 — "최근 1초 최대 간격"이라 이어진 뒤에도 1초 더 나쁘게 보인다.
        private void Outage(double gap)
        {
            for (double g = 0.02; g < gap; g += 0.016, now += 0.016)
            {
                j.Update(now, Rtt, Jitter, g, SnapAvg);
            }
            Run(1.0, snapMax: gap);
        }

        private void LateWindow(int ticks)
        {
            j.OnTimingWindow(now, ticks, ticks, 0);
            Run(0.1);
        }

        [Test]
        public void OneShortOutage_NoAlert()
        {
            Outage(0.45);
            Assert.AreEqual(NetworkQualityLevel.Critical, j.Level, "양성 대조 — 개발용 단계는 심각이다");
            Assert.IsFalse(j.AlertVisible);
        }

        //  한 번 끊기면 들어오는 쪽·나가는 쪽이 같이 나빠지고, 늦은 입력은 두 창에 걸쳐 온다 — 그래도 한 번이다.
        [Test]
        public void OneOutage_SeenByBothDirections_IsStillOne()
        {
            Outage(0.3);
            LateWindow(15);
            Run(0.4);
            LateWindow(7);
            Assert.IsFalse(j.AlertVisible);
        }

        [Test]
        public void TwoShortOutages_Within10s_Alert()
        {
            LateWindow(7);
            Run(7);
            Assert.IsFalse(j.AlertVisible);
            LateWindow(7);
            Assert.IsTrue(j.AlertVisible);
        }

        [Test]
        public void TwoShortOutages_FarApart_NoAlert()
        {
            LateWindow(14);
            Run(11);
            LateWindow(14);
            Assert.IsFalse(j.AlertVisible);
        }

        //  짧은 끊김이 쉬지 않고 이어지면 "한 번"으로 뭉쳐 영영 안 뜨면 안 된다.
        [Test]
        public void ContinuousTrouble_Alerts()
        {
            for (int i = 0; i < 6; i++)
            {
                LateWindow(8);
                Run(0.4);
            }
            Assert.IsTrue(j.AlertVisible);
        }

        [Test]
        public void HalfSecondSilence_AlertsAtOnce()
        {
            Run(0.1, snapMax: 0.5);
            Assert.IsTrue(j.AlertVisible);
        }

        [Test]
        public void HalfSecondLateInput_AlertsAtOnce()
        {
            LateWindow(25);
            Assert.IsTrue(j.AlertVisible);
        }

        [Test]
        public void SustainedVeryHighPing_Alerts_But200msDoesNot()
        {
            Run(5, rtt: 0.2);
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
            Assert.IsFalse(j.AlertVisible);
            Run(0.1, rtt: 0.25);
            Assert.IsTrue(j.AlertVisible);
        }

        [Test]
        public void MildSignals_NeverAlert()
        {
            for (int i = 0; i < 20; i++)
            {
                LateWindow(4);
                Run(0.4, snapMax: 0.15, jitter: 0.09);
            }
            Assert.AreEqual(NetworkQualityLevel.Warning, j.Level);
            Assert.IsFalse(j.AlertVisible);
        }

        [Test]
        public void Alert_GoesAway_3sAfterLastSevereSignal()
        {
            LateWindow(25);
            Run(2.7);
            Assert.IsTrue(j.AlertVisible);
            Run(0.3);
            Assert.IsFalse(j.AlertVisible);
        }

        //  가벼운 흔들림이 남아 있다고 아이콘을 붙잡아 두지 않는다.
        [Test]
        public void MildSignals_DoNotKeepAlertUp()
        {
            LateWindow(25);
            Run(3.1, snapMax: 0.15, jitter: 0.09);
            Assert.IsFalse(j.AlertVisible);
        }

        [Test]
        public void SevereSignals_WhileShown_KeepIt()
        {
            LateWindow(25);
            Run(2);
            LateWindow(7);
            Run(2);
            Assert.IsTrue(j.AlertVisible);
        }

        //  지하철 판(12-26)은 5~9초마다 끊겼다 — 그 사이 꺼졌다 켜졌다 하면 안 된다. 10초 조용하면 끈다.
        [TestCase(5)]
        [TestCase(7)]
        [TestCase(9)]
        public void RepeatedOutages_DoNotBlink(double period)
        {
            LateWindow(7);
            Run(period);
            for (int i = 0; i < 4; i++)
            {
                LateWindow(7);
                Run(period);
                Assert.IsTrue(j.AlertVisible, $"되풀이 {i}");
            }
            Run(10 - period);
            Assert.IsFalse(j.AlertVisible);
        }

        //  긴 끊김 하나는 되풀이가 아니다 — 3초 뒤 꺼진다.
        [Test]
        public void OneLongOutage_IsNotRepeating()
        {
            Outage(1.5);
            Assert.IsTrue(j.AlertVisible);
            Run(3.1);
            Assert.IsFalse(j.AlertVisible);
        }

        //  보낸 입력이 늦는 게 아니라 통째로 사라지면 "가장 늦은 입력"은 멀쩡하고 빈 번호만 는다.
        [Test]
        public void LostInputs_CountLikeLateOnes()
        {
            j.OnTimingWindow(now, 1, 0, 47);
            Run(0.1);
            Assert.IsTrue(j.AlertVisible, "약 0.9초치가 사라졌다");
        }

        [Test]
        public void ShortInputLoss_AlertsOnlyWhenRepeated()
        {
            j.OnTimingWindow(now, 1, 0, 8);
            Run(5);
            Assert.IsFalse(j.AlertVisible);
            j.OnTimingWindow(now, 1, 0, 8);
            Run(0.1);
            Assert.IsTrue(j.AlertVisible);
        }

        [Test]
        public void FewLostInputs_NeverAlert()
        {
            for (int i = 0; i < 10; i++)
            {
                j.OnTimingWindow(now, 1, 0, 3);
                Run(1);
            }
            Assert.IsFalse(j.AlertVisible);
        }

        [Test]
        public void InputsMissing_BecausePhoneFroze_IsNotNetwork()
        {
            j.OnTimingWindow(now, 1, 0, 30, hitchTicks: 30);
            Run(0.1);
            Assert.IsFalse(j.AlertVisible);
        }

        [Test]
        public void AfterRepeatEnds_NextSingleLongOutage_HoldsOnlyThreeSeconds()
        {
            LateWindow(7);
            Run(5);
            LateWindow(7);
            Run(20);
            LateWindow(25);
            Run(3);
            Assert.IsFalse(j.AlertVisible);
        }

        [Test]
        public void GracePeriod_DoesNotCount()
        {
            now = 1;
            LateWindow(30);
            Run(2.5);
            LateWindow(7);
            Assert.IsFalse(j.AlertVisible);
        }
    }
}
