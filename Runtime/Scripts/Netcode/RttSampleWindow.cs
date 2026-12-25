using System;
using System.Collections.Generic;

namespace GameFramework.Netcode
{
    /// <summary>
    /// 핑 하나하나(왕복 시간, 초)를 최근 몇 초만 들고 있는 창. 평균 핑은 순간 튐을 감추므로,
    /// "지금 핑이 흔들리나"(표준편차)와 개발 화면의 순간 핑 그래프는 이걸로 본다. 순수 — EditMode 시험.
    /// </summary>
    public sealed class RttSampleWindow
    {
        private readonly double keepSeconds;
        private readonly Queue<(double time, double rtt)> samples = new Queue<(double, double)>();

        public RttSampleWindow(double keepSeconds = 10.0)
        {
            this.keepSeconds = keepSeconds;
        }

        public int Count => samples.Count;

        public void Add(double now, double rttSeconds)
        {
            samples.Enqueue((now, rttSeconds));
            while (samples.Count > 0 && samples.Peek().time < now - keepSeconds)
            {
                samples.Dequeue();
            }
        }

        /// <summary>받는 쪽을 비우고 오래된 것부터 채운다(그래프가 매 프레임 같은 리스트를 다시 쓰게).</summary>
        public void CopyTo(List<(double time, double rtt)> into)
        {
            into.Clear();
            into.AddRange(samples);
        }

        /// <summary>최근 <paramref name="windowSeconds"/> 안 표본의 평균(초). 표본이 <paramref name="minSamples"/>개 미만이면 음수(아직 모른다).</summary>
        public double Mean(double now, double windowSeconds = 3.0, int minSamples = 5)
        {
            int n = 0;
            double sum = 0;
            foreach (var (time, rtt) in samples)
            {
                if (time >= now - windowSeconds)
                {
                    n++;
                    sum += rtt;
                }
            }
            return n > 0 && n >= minSamples ? sum / n : -1;
        }

        /// <summary>최근 <paramref name="windowSeconds"/> 안 표본의 표준편차(초). 표본이 2개 미만이면 0.
        /// 표본이 10개 이상이면 가장 큰 값 하나는 뺀다 — 한 번 튄 것은 "흔들림"이 아니다.</summary>
        public double StdDev(double now, double windowSeconds = 3.0)
        {
            int n = 0;
            double sum = 0, sumSq = 0, largest = 0;
            foreach (var (time, rtt) in samples)
            {
                if (time < now - windowSeconds)
                {
                    continue;
                }
                n++;
                sum += rtt;
                sumSq += rtt * rtt;
                largest = Math.Max(largest, rtt);
            }
            if (n >= 10)
            {
                n--;
                sum -= largest;
                sumSq -= largest * largest;
            }
            if (n < 2)
            {
                return 0;
            }
            double mean = sum / n;
            return Math.Sqrt(Math.Max(0, sumSq / n - mean * mean));
        }
    }
}
