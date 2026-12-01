using UnityEngine;

/// <summary>
/// 플레이어 편(터렛·드론)이 공격할 수 있는 적의 공통 기반. 일반 적(Enemy)과 보스(BossEnemy)가 상속한다.
/// 예전에는 터렛이 Enemy 컴포넌트와 "Enemy" 태그만 후보로 받아 보스를 공격하지 못했다.
/// 인터페이스가 아니라 MonoBehaviour 기반 클래스로 둔 이유: 터렛이 파괴된 대상을 Unity의 null 비교로 걸러야 하기 때문이다.
/// </summary>
public abstract class CombatTarget : MonoBehaviour, IDamageable
{
    public abstract bool IsDead { get; }

    /// <summary>터렛이 조준할 지점. 루트는 발밑이라 몸통을 가리키는 Transform을 돌려준다.</summary>
    public abstract Transform AimPoint { get; }

    public abstract void TakeDamage(DamageInfo info);

    /// <summary>
    /// 사망 알림 구독. 적 종류마다 이미 쓰는 사망 이벤트가 달라(Enemy.OnEnemyDied 등) 그 이벤트에 연결하는 방식으로 둔다.
    /// 해제할 때는 구독할 때와 같은 대리자 인스턴스를 넘겨야 한다.
    /// </summary>
    public abstract void AddDeathListener(System.Action<CombatTarget> listener);
    public abstract void RemoveDeathListener(System.Action<CombatTarget> listener);
}
