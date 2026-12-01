using UnityEngine;

/// <summary>
/// 배회 목적지 후보 계산. 상태가 없는 순수 함수라 EditMode 테스트로 검증한다.
/// 예전에는 월드 원점 기준 ±roamRange 사각형에서 골라, 맵 밖·NavMesh 밖 목적지가 생기고
/// 맵이 원점에 있지 않으면(랜덤 맵) 적이 엉뚱한 곳으로 몰렸다. 이제 스폰 지점을 중심으로 고른다.
/// 난수는 System.Random을 받아 시드를 주입할 수 있게 한다(같은 시드 → 같은 경로, 랜덤 맵·멀티 동기화 대비).
/// </summary>
public static class EnemyRoaming
{
    /// <summary>center를 중심으로 반지름 radius 원판 안의 점을 고르게 고른다. 높이는 center와 같다.</summary>
    public static Vector3 PickPointInRadius(Vector3 center, float radius, System.Random random)
    {
        if (radius <= 0f) return center;
        // 반지름을 그냥 균등하게 뽑으면 중심 쪽에 몰리므로 제곱근을 취한다.
        double angle = random.NextDouble() * 2.0 * System.Math.PI;
        double distance = System.Math.Sqrt(random.NextDouble()) * radius;
        return new Vector3(
            center.x + (float)(System.Math.Cos(angle) * distance),
            center.y,
            center.z + (float)(System.Math.Sin(angle) * distance));
    }
}
