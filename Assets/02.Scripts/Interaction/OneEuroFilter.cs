using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// One Euro Filter (Casiez et al. 2012) — 노이즈가 있는 실시간 신호용 적응형 저역통과 필터.
    ///
    /// <para><b>핵심 아이디어:</b> 정지 시엔 강하게 스무딩(떨림 제거),
    /// 빠른 움직임엔 약하게 스무딩(반응 지연 최소화). cutoff가 신호의 미분치에 따라 적응적으로 변함.</para>
    ///
    /// <para><b>튜닝 파라미터:</b></para>
    /// <list type="bullet">
    ///   <item><c>MinCutoff</c>: 정지 시 스무딩 강도. 작을수록 더 부드러움 (떨림 ↓, 지연 ↑).</item>
    ///   <item><c>Beta</c>: 빠른 움직임에서의 반응성. 클수록 추적 빠름 (지연 ↓, 떨림 보존 ↑).</item>
    ///   <item><c>DCutoff</c>: 미분 신호 자체의 저역통과. 보통 1.0 그대로.</item>
    /// </list>
    ///
    /// <para>VR 손 추적 권장 시작값: MinCutoff=1.0, Beta=0.5, DCutoff=1.0</para>
    /// </summary>
    public class OneEuroFilterFloat
    {
        public float MinCutoff = 1f;
        public float Beta      = 0.5f;
        public float DCutoff   = 1f;

        private float _xPrev;
        private float _dxPrev;
        private bool  _initialized;

        public void Reset() => _initialized = false;

        public float Filter(float x, float dt)
        {
            if (!_initialized)
            {
                _xPrev = x;
                _dxPrev = 0f;
                _initialized = true;
                return x;
            }

            if (dt <= 0f) dt = 1f / 60f;

            // 1. 미분치(속도) 추정 + 미분 신호에 저역통과
            float dx = (x - _xPrev) / dt;
            float aDx = SmoothingFactor(DCutoff, dt);
            float dxFiltered = aDx * dx + (1f - aDx) * _dxPrev;

            // 2. 적응형 cutoff (속도가 빠를수록 cutoff ↑ → 덜 스무딩)
            float cutoff = MinCutoff + Beta * Mathf.Abs(dxFiltered);
            float aX = SmoothingFactor(cutoff, dt);
            float xFiltered = aX * x + (1f - aX) * _xPrev;

            _xPrev = xFiltered;
            _dxPrev = dxFiltered;
            return xFiltered;
        }

        private static float SmoothingFactor(float cutoff, float dt)
        {
            // tau = 1 / (2π·fc), α = 1 / (1 + τ/dt)
            float tau = 1f / (2f * Mathf.PI * cutoff);
            return 1f / (1f + tau / dt);
        }
    }

    /// <summary>Vector3 전용 One Euro Filter (x/y/z 독립 필터링).</summary>
    public class OneEuroFilterVector3
    {
        private readonly OneEuroFilterFloat _x = new OneEuroFilterFloat();
        private readonly OneEuroFilterFloat _y = new OneEuroFilterFloat();
        private readonly OneEuroFilterFloat _z = new OneEuroFilterFloat();

        public float MinCutoff
        {
            get => _x.MinCutoff;
            set { _x.MinCutoff = _y.MinCutoff = _z.MinCutoff = value; }
        }
        public float Beta
        {
            get => _x.Beta;
            set { _x.Beta = _y.Beta = _z.Beta = value; }
        }
        public float DCutoff
        {
            get => _x.DCutoff;
            set { _x.DCutoff = _y.DCutoff = _z.DCutoff = value; }
        }

        public void Reset()
        {
            _x.Reset(); _y.Reset(); _z.Reset();
        }

        public Vector3 Filter(Vector3 v, float dt)
        {
            return new Vector3(
                _x.Filter(v.x, dt),
                _y.Filter(v.y, dt),
                _z.Filter(v.z, dt)
            );
        }
    }
}
