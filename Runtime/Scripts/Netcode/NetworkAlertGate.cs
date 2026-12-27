namespace GameFramework.Netcode
{
    /// <summary>
    /// 플레이어에게 연결 경고를 보일지 정한다. 이동 중인 폰은 기지국을 갈아탈 때마다 0.1~0.3초씩 끊기고, 그 한 번은 서버가 직전 이동을
    /// 이어 줘 거의 티가 안 난다 — 그래서 크게 끊긴 일이 되풀이되거나, 한 번이라도 길 때만 켠다.
    /// 크게 끊겼다는 판단은 <see cref="NetworkQualityJudge"/>의 심각 신호를 그대로 받는다. 순수 — EditMode 시험.
    /// </summary>
    public sealed class NetworkAlertGate
    {
        //  끊김 한 번이 여러 신호로 이어져 온다(최근 1초 최대 간격, 0.5초마다 오는 입력 요약) — 시작부터 이만큼은 한 번으로 친다.
        private const double SameOutageSeconds = 2;
        private const double RepeatSeconds = 10;
        private const double HoldSeconds = 3;
        //  5초쯤마다 되풀이해 끊기는 동안 꺼졌다 켜졌다 하지 않게 더 붙잡는다.
        private const double RepeatHoldSeconds = 6;

        private double outageStartedAt = double.NegativeInfinity;
        private double lastSevereAt = double.NegativeInfinity;
        private bool repeating;

        public bool Visible { get; private set; }

        /// <summary>크게 끊긴 신호. <paramref name="immediate"/>면 되풀이를 기다리지 않고 켠다.</summary>
        public void OnSevere(double now, bool immediate)
        {
            double sinceStart = now - outageStartedAt;
            if (sinceStart >= SameOutageSeconds)
            {
                repeating |= sinceStart < RepeatSeconds;
                outageStartedAt = now;
            }
            lastSevereAt = now;
            Visible |= immediate || repeating;
        }

        public void Update(double now)
        {
            if (now - lastSevereAt >= (repeating ? RepeatHoldSeconds : HoldSeconds))
            {
                Visible = false;
                repeating = false;
            }
        }
    }
}
