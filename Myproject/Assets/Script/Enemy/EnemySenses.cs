using UnityEngine;

/// <summary>
/// 적의 감지·추적·공격 거리 판정. 상태가 없는 순수 함수라 EditMode 테스트로 검증한다.
/// 예전에는 트리거 콜라이더 두 개(감지·공격)의 Enter/Exit로 판정했는데, 같은 Rigidbody에 붙어 있어
/// 공격 범위만 벗어나도 감지가 풀렸다. 매번 거리로 확인하면 이벤트가 섞이거나 빠질 일이 없다.
/// 거리는 수평(XZ) 기준이다. 비행 적은 공중에 떠 있어 높이 차이를 넣으면 같은 위치에서도 범위가 달라진다.
/// </summary>
public static class EnemySenses
{
    public static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    /// <summary>
    /// 새 대상을 발견할 수 있는지. 앞쪽 시야(viewDistance, viewAngle) 안이거나, 방향과 관계없이 nearRadius 안이면 발견한다.
    /// </summary>
    public static bool CanDetect(Vector3 self, Vector3 forward, Vector3 target, float viewDistance, float viewAngle, float nearRadius)
    {
        float distance = HorizontalDistance(self, target);
        if (distance <= nearRadius) return true;
        if (distance > viewDistance) return false;

        Vector3 toTarget = target - self;
        toTarget.y = 0f;
        forward.y = 0f;
        if (toTarget.sqrMagnitude < 0.0001f || forward.sqrMagnitude < 0.0001f) return true;
        return Vector3.Angle(forward, toTarget) <= viewAngle * 0.5f;
    }

    /// <summary>
    /// 이미 쫓는 대상을 계속 쫓을지. 발견 거리보다 긴 loseDistance를 쓰면 경계에서 쫓았다 멈췄다를 반복하지 않는다.
    /// </summary>
    public static bool ShouldKeepTarget(Vector3 self, Vector3 target, float loseDistance)
    {
        return HorizontalDistance(self, target) <= loseDistance;
    }

    /// <summary>
    /// 피격 직후(now &lt; aggroUntil)에는 거리와 관계없이 쫓는다. 멀리서 맞아도 바로 포기하지 않게 하기 위함이다.
    /// </summary>
    public static bool ShouldKeepTarget(Vector3 self, Vector3 target, float loseDistance, float now, float aggroUntil)
    {
        return now < aggroUntil || ShouldKeepTarget(self, target, loseDistance);
    }

    /// <summary>
    /// 공격 범위 판정. 이미 공격 중이면 margin만큼 더 멀어져야 해제해 경계에서의 깜빡임을 막는다.
    /// </summary>
    public static bool IsInAttackRange(Vector3 self, Vector3 target, float attackRange, bool wasAttacking, float margin)
    {
        float limit = wasAttacking ? attackRange + margin : attackRange;
        return HorizontalDistance(self, target) <= limit;
    }
}
