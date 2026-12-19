using System.Collections.Generic;
using GameFramework.Netcode;
using NUnit.Framework;

namespace GameFramework.Tests.Netcode
{
    public class RttSampleWindowTests
    {
        [Test]
        public void StdDev_FewerThanTwoSamples_IsZero()
        {
            var w = new RttSampleWindow();
            Assert.AreEqual(0.0, w.StdDev(1.0), 1e-9);
            w.Add(1.0, 0.2);
            Assert.AreEqual(0.0, w.StdDev(1.0), 1e-9);
        }

        [Test]
        public void StdDev_ConstantRtt_IsZero()
        {
            var w = new RttSampleWindow();
            for (int i = 0; i < 10; i++) w.Add(i * 0.1, 0.06);
            Assert.AreEqual(0.0, w.StdDev(0.9), 1e-9);
        }

        [Test]
        public void StdDev_TwoValues()
        {
            var w = new RttSampleWindow();
            w.Add(1.0, 0.05);
            w.Add(1.1, 0.15);
            Assert.AreEqual(0.05, w.StdDev(1.1), 1e-9);
        }

        [Test]
        public void StdDev_OnlyLastThreeSeconds()
        {
            var w = new RttSampleWindow();
            w.Add(0.0, 0.5);    // 3초 밖
            w.Add(5.0, 0.05);
            w.Add(5.1, 0.05);
            Assert.AreEqual(0.0, w.StdDev(5.1), 1e-9);
        }

        [Test]
        public void OldSamplesExpire()
        {
            var w = new RttSampleWindow();
            w.Add(0.0, 0.05);
            w.Add(11.0, 0.05);
            Assert.AreEqual(1, w.Count);
        }

        [Test]
        public void CopyTo_OldestFirst()
        {
            var w = new RttSampleWindow();
            w.Add(1.0, 0.05);
            w.Add(2.0, 0.07);
            var into = new List<(double time, double rtt)> { (9, 9) };
            w.CopyTo(into);
            Assert.AreEqual(2, into.Count, "받는 쪽을 비우고 채운다");
            Assert.AreEqual(1.0, into[0].time, 1e-9);
            Assert.AreEqual(0.07, into[1].rtt, 1e-9);
        }
    }
}
