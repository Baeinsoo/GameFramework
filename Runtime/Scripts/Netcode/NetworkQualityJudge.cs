using System;

namespace GameFramework.Netcode
{
    public enum NetworkQualityLevel
    {
        None,
        Warning,
        Critical,
    }

    [Flags]
    public enum NetworkQualityCause
    {
        None = 0,
        InputLate = 1,      // 내 입력이 서버에 늦게 가거나 버려졌다(나가는 쪽)
        IncomingLate = 2,   // 서버 소식(스냅샷)이 늦게 온다(들어오는 쪽)
        HighPing = 4,
        PingJitter = 8,
    }

    /// <summary>판정 문턱. 초 단위(틱 수인 것은 틱). 시작값은 spec 2026-12-19 §3.1 — 실기기로 맞춘다.</summary>
    public readonly struct NetworkQualityThresholds
    {
        public readonly int InputWarnMaxD;
        public readonly int InputCriticalMaxD;
        public readonly double IncomingAverageFactor;
        public readonly double IncomingWarnSeconds;
        public readonly double IncomingCriticalSeconds;
        public readonly double PingWarnSeconds;
        public readonly double PingCriticalSeconds;
        public readonly double JitterWarnSeconds;
        public readonly double QuietSeconds;
        public readonly double GraceSeconds;

        public NetworkQualityThresholds(int inputWarnMaxD, int inputCriticalMaxD,
            double incomingAverageFactor, double incomingWarnSeconds, double incomingCriticalSeconds,
            double pingWarnSeconds, double pingCriticalSeconds, double jitterWarnSeconds,
            double quietSeconds, double graceSeconds)
        {
            InputWarnMaxD = inputWarnMaxD;
            InputCriticalMaxD = inputCriticalMaxD;
            IncomingAverageFactor = incomingAverageFactor;
            IncomingWarnSeconds = incomingWarnSeconds;
            IncomingCriticalSeconds = incomingCriticalSeconds;
            PingWarnSeconds = pingWarnSeconds;
            PingCriticalSeconds = pingCriticalSeconds;
            JitterWarnSeconds = jitterWarnSeconds;
            QuietSeconds = quietSeconds;
            GraceSeconds = graceSeconds;
        }

        //  입력 1틱 늦음은 정상 Wi-Fi에서도 약 1% 생기고 끌림이 0.43 m 이하라 경고가 아니다(12-19 측정). 두 번 이어지면 겹쳐 보낸 사본이
        //  다시 세어져 maxD가 2로 보이므로 경고는 3틱부터.
        public static NetworkQualityThresholds Default => new NetworkQualityThresholds(
            inputWarnMaxD: 3, inputCriticalMaxD: 6,
            incomingAverageFactor: 4, incomingWarnSeconds: 0.100, incomingCriticalSeconds: 0.250,
            pingWarnSeconds: 0.150, pingCriticalSeconds: 0.250, jitterWarnSeconds: 0.040,
            quietSeconds: 3, graceSeconds: 3);
    }

    /// <summary>
    /// 연결이 판에 영향을 주고 있는지 판정한다 — 핑 숫자보다 "입력이 늦게 갔나 / 소식이 늦게 왔나"를 먼저 본다.
    /// 단계는 원인마다 마지막으로 나쁜 신호가 온 시각으로 정한다: 그 뒤 <c>QuietSeconds</c>가 지나야 한 단계 내려간다(깜박임 방지).
    /// 순수 — EditMode 시험.
    /// </summary>
    public sealed class NetworkQualityJudge
    {
        private const int CauseCount = 4;
        //  한 번이라도 이만큼 끊기면 바로 알린다(0.5초 = 25틱).
        private const int LongOutageTicks = 25;
        private const double LongOutageSeconds = 0.5;

        private readonly NetworkQualityThresholds t;
        private readonly double[] lastWarnAt = new double[CauseCount];
        private readonly double[] lastCriticalAt = new double[CauseCount];
        private double begunAt = double.NaN;
        private int lateAwaitingGap;
        private readonly NetworkAlertGate alert = new NetworkAlertGate();

        public NetworkQualityJudge(NetworkQualityThresholds thresholds)
        {
            t = thresholds;
            for (int i = 0; i < CauseCount; i++)
            {
                lastWarnAt[i] = double.NegativeInfinity;
                lastCriticalAt[i] = double.NegativeInfinity;
            }
        }

        public NetworkQualityLevel Level { get; private set; }

        public NetworkQualityCause Causes { get; private set; }

        /// <summary>플레이어 화면에 경고를 보일까. <see cref="Level"/>은 개발용이라 짧은 흔들림 하나에도 오르지만 이건 아니다.</summary>
        public bool AlertVisible => alert.Visible;

        /// <summary>첫 스냅샷을 받은 시각. 그 전과 그 뒤 <c>GraceSeconds</c> 동안은 판정하지 않는다(접속 직후 값은 들쭉날쭉).</summary>
        public void Begin(double now)
        {
            begunAt = now;
        }

        /// <summary>
        /// 서버 입력 타이밍 창이 도착할 때 한 번. 같은 창을 여러 번 넣으면 조용함 시계가 밀린다.
        /// <para>서버는 1틱만 늦어도 그 입력을 버리고(<paramref name="pruneCount"/>), 버린 번호를 다음 소비 때 빈 번호
        /// (<paramref name="seqGapCount"/>)로 또 센다. 그래서 버린 수로는 경고하지 않고, 버린 수로 설명되지 않는 빈 번호만
        /// 정말 사라진 입력으로 본다. 얼마나 늦었나는 <paramref name="maxD"/>가 말한다.</para>
        /// </summary>
        /// <param name="hitchTicks">폰이 멈춰 입력을 못 보낸 틱 수 — 늦은 틱에서 그만큼 뺀다.</param>
        public void OnTimingWindow(double now, int maxD, int pruneCount, int seqGapCount, int hitchTicks = 0)
        {
            int lost = Math.Max(0, seqGapCount - lateAwaitingGap - pruneCount);
            //  앞 창에서 버린 것의 빈 번호는 늦어도 바로 다음 창에 온다 — 그보다 오래 들고 있지 않는다.
            lateAwaitingGap = Math.Max(0, pruneCount - Math.Max(0, seqGapCount - lateAwaitingGap));

            if (Judging(now) == false)
            {
                return;
            }
            int late = maxD - hitchTicks;
            if (late >= t.InputCriticalMaxD)
            {
                Mark(NetworkQualityCause.InputLate, now, critical: true);
            }
            else if (late >= t.InputWarnMaxD || lost >= 1)
            {
                Mark(NetworkQualityCause.InputLate, now, critical: false);
            }

            //  통째로 사라진 입력은 늦게 온 것으로 안 잡힌다 — 사라진 틱 수도 끊긴 길이로 본다.
            int outageTicks = Math.Max(late, lost - hitchTicks);
            if (outageTicks >= t.InputCriticalMaxD)
            {
                alert.OnSevere(now, immediate: outageTicks >= LongOutageTicks);
            }
        }

        /// <summary>매 프레임. 들어오는 쪽·핑을 보고, 단계와 원인을 다시 계산한다.</summary>
        public void Update(double now, double rttSeconds, double jitterSeconds, double snapRecentMaxSeconds, double snapAverageSeconds)
        {
            if (Judging(now))
            {
                //  평균이 아직 없으면(표본 0) "평균의 몇 배"를 잴 수 없다.
                if (snapAverageSeconds > 0 && snapRecentMaxSeconds >= snapAverageSeconds * t.IncomingAverageFactor)
                {
                    if (snapRecentMaxSeconds >= t.IncomingCriticalSeconds)
                    {
                        Mark(NetworkQualityCause.IncomingLate, now, critical: true);
                        alert.OnSevere(now, immediate: snapRecentMaxSeconds >= LongOutageSeconds);
                    }
                    else if (snapRecentMaxSeconds >= t.IncomingWarnSeconds)
                    {
                        Mark(NetworkQualityCause.IncomingLate, now, critical: false);
                    }
                }
                if (rttSeconds >= t.PingCriticalSeconds)
                {
                    Mark(NetworkQualityCause.HighPing, now, critical: true);
                    alert.OnSevere(now, immediate: true);
                }
                else if (rttSeconds >= t.PingWarnSeconds)
                {
                    Mark(NetworkQualityCause.HighPing, now, critical: false);
                }
                if (jitterSeconds >= t.JitterWarnSeconds)
                {
                    Mark(NetworkQualityCause.PingJitter, now, critical: false);
                }
            }

            alert.Update(now);

            var level = NetworkQualityLevel.None;
            var causes = NetworkQualityCause.None;
            for (int i = 0; i < CauseCount; i++)
            {
                if (now - lastCriticalAt[i] < t.QuietSeconds)
                {
                    level = NetworkQualityLevel.Critical;
                    causes |= (NetworkQualityCause)(1 << i);
                }
                //  심각이 끝나도 바로 없음으로 가지 않고 경고를 한 번 더 거친다(한 단계씩 내린다).
                else if (now - Math.Max(lastWarnAt[i], lastCriticalAt[i] + t.QuietSeconds) < t.QuietSeconds)
                {
                    if (level == NetworkQualityLevel.None)
                    {
                        level = NetworkQualityLevel.Warning;
                    }
                    causes |= (NetworkQualityCause)(1 << i);
                }
            }
            Level = level;
            Causes = causes;
        }

        private bool Judging(double now) => double.IsNaN(begunAt) == false && now >= begunAt + t.GraceSeconds;

        private void Mark(NetworkQualityCause cause, double now, bool critical)
        {
            int i = Index(cause);
            lastWarnAt[i] = Math.Max(lastWarnAt[i], now);
            if (critical)
            {
                lastCriticalAt[i] = Math.Max(lastCriticalAt[i], now);
            }
        }

        private static int Index(NetworkQualityCause cause)
        {
            int v = (int)cause, i = 0;
            while (v > 1)
            {
                v >>= 1;
                i++;
            }
            return i;
        }
    }
}
