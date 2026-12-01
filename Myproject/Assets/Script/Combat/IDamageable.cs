using UnityEngine;

/// <summary>
/// 한 번의 피격 정보. 데미지 외의 값(공격자·위치·방향)을 함께 넘겨, 받는 쪽이 반격 대상·피격 방향·이펙트를 정한다.
/// 넉백·경직 세기처럼 공격마다 다른 값이 생기면 여기에 추가한다.
/// </summary>
public struct DamageInfo
{
    public float Amount;
    /// <summary>공격한 플레이어. 터렛·드론처럼 알 수 없으면 null.</summary>
    public Player Attacker;
    public Vector3 Point;
    /// <summary>공격이 날아온 방향(정규화). 모르면 zero.</summary>
    public Vector3 Direction;

    public DamageInfo(float amount, Player attacker = null, Vector3 point = default, Vector3 direction = default)
    {
        Amount = amount;
        Attacker = attacker;
        Point = point;
        Direction = direction;
    }
}

/// <summary>
/// 데미지를 받는 대상의 공통 경로. 탄환이 태그 문자열("Enemy"/"BossEnemy")로 분기해 타입마다 다른 TakeDamage를
/// 호출하던 것을 하나로 모은다. 새 적 종류가 생겨도 탄환·터렛을 고치지 않아도 된다.
/// </summary>
public interface IDamageable
{
    bool IsDead { get; }
    void TakeDamage(DamageInfo info);
}
