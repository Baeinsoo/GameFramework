namespace GameFramework.Netcode
{
    /// <summary>
    /// 플레이어에게 연결 경고를 보일지 정한다. 이동 중인 폰은 기지국을 갈아탈 때마다 0.1~0.3초씩 끊기고, 그 한 번은 서버가 직전 이동을
    /// 이어 줘 거의 티가 안 난다 — 그래서 크게 끊긴 일이 되풀이되거나, 한 번이라도 길 때만 켠다.
    /// 크게 끊겼다는 판단은 <see cref="NetworkQualityJudge"/>의 심각 신호를 그대로 받는다. 순수 — EditMode 시험.
    /// </summary>
    public sealed class NetworkAlertGate
    {
        //  끊김 한 번이 여러 신호로 이어져 온다(최근 1초 최대 간격, 0.5초마다 오는 입력 요약) — 이만큼 조용해야 다음 끊김으로 센다.
        private const double OutageGapSeconds = 1;
        //  끊김 하나의 신호는 2초 안에 끝난다. 그보다 이어지면 계속 나쁜 것이다.
        private const double ContinuousSeconds = 2;
        private const double RepeatSeconds = 10;
        private const double HoldSeconds = 3;

        private double outageStartedAt = double.NegativeInfinity;
        private double lastSevereAt = double.NegativeInfinity;
        private bool repeating;

        public bool Visible { get; private set; }

        /// <summary>크게 끊긴 신호. <paramref name="immediate"/>면 되풀이를 기다리지 않고 켠다.</summary>
        public void OnSevere(double now, bool immediate)
        {
            double quiet = now - lastSevereAt;
            if (quiet >= OutageGapSeconds)
            {
                repeating |= quiet < RepeatSeconds;
                outageStartedAt = now;
            }
            lastSevereAt = now;
            Visible |= immediate || repeating || now - outageStartedAt >= ContinuousSeconds;
        }

        public void Update(double now)
        {
            //  되풀이 중에는 다음 끊김을 기다리는 시간만큼 붙잡는다 — 더 일찍 끄면 끊길 때마다 깜박인다.
            if (now - lastSevereAt >= (repeating ? RepeatSeconds : HoldSeconds))
            {
                Visible = false;
                repeating = false;
            }
        }
    }
}
