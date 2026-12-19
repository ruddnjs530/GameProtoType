using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

public enum TurretState { Idle, Attack}

public class TurretObject : MonoBehaviour
{
    public TurretState turretState;
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private Transform firePos;
    private float rateOfFire = 1f;
    private float currentRateOfFire = 1f;

    private Quaternion originalRotation;

    private GameObject attackTarget;

    // 갱신 주기. 필드 이름은 프리팹에 저장된 값을 유지하려고 바꾸지 않는다.
    [SerializeField, Min(0.01f)] private float priorityRefreshInterval = 0.5f;
    private float priorityRefreshElapsed;
    // 범위 안의 적(후보)과 그 적의 콜라이더 중 트리거 안에 있는 것들. 후보 집합이자 다중 콜라이더 참조 카운트다.
    // 가장 가까운 적은 갱신할 때 이 집합을 한 번 훑어 고른다(예전에는 최소 힙을 따로 유지했다).
    private readonly Dictionary<CombatTarget, HashSet<Collider>> detectedColliders =
        new Dictionary<CombatTarget, HashSet<Collider>>();
    // 순회 중에는 Dictionary를 바꿀 수 없어 지울 후보를 모아 두는 버퍼. 매번 새로 만들지 않으려고 재사용한다.
    private readonly List<CombatTarget> staleCandidates = new List<CombatTarget>();
    // 사망 알림 구독·해제에 같은 대리자 인스턴스를 써야 해제가 되므로 한 번 만들어 재사용한다.
    private System.Action<CombatTarget> deathHandler;
    private System.Action<CombatTarget> DeathHandler => deathHandler ??= RemoveCandidate;
    private DroneObject drone;
    // 드론에 달리지 않은 터렛(현재 씬에는 없음)의 데미지. 드론 터렛은 주인 플레이어의 데미지를 따른다(예전 전역 bulletDamage와 같은 값).
    [SerializeField] private int defaultDamage = 10;

    // 타겟 탐색 비용을 Profiler에서 보기 위한 구간 표시. Profiler가 꺼져 있으면 비용이 거의 없다.
    private static readonly ProfilerMarker UpdateTargetingMarker = new ProfilerMarker("TurretObject.UpdateTargeting");
    private static readonly ProfilerMarker RefreshMarker = new ProfilerMarker("TurretObject.RefreshCandidates");
    private static readonly ProfilerMarker RegisterMarker = new ProfilerMarker("TurretObject.RegisterCandidate");
    private static readonly ProfilerMarker RemoveMarker = new ProfilerMarker("TurretObject.RemoveCandidate");

    public delegate void AttackStateHandler();
    public event AttackStateHandler OnIsAttack;

    // Start is called before the first frame update
    private void Start()
    {
        turretState = TurretState.Idle;
        originalRotation = transform.rotation;

        attackTarget = null;
        drone = GetComponentInParent<DroneObject>();
        if (drone != null) drone.OnPlayerTooFar += HandleDroneTooFar;

        originalRotation = transform.rotation;
    }

    // Update is called once per frame
    private void Update()
    {
        UpdateTargeting(Time.deltaTime);
        switch (turretState)
        {
            case TurretState.Idle:
                if (attackTarget != null)
                {
                    turretState = TurretState.Attack;
                    break;
                }
                SmoothRotateToZeroXZ();
                RotateAroundYAxis();
                //float newYRotation = Mathf.LerpAngle(transform.rotation.eulerAngles.y, originalRotation.eulerAngles.y, 100 * Time.deltaTime);
                //transform.rotation = Quaternion.Euler(transform.rotation.eulerAngles.x, newYRotation, transform.rotation.eulerAngles.z);

                //if (Quaternion.Angle(transform.rotation, Quaternion.Euler(0, newYRotation, 0)) < 0.1f)
                //{
                //    transform.Rotate(0, 50f * Time.deltaTime, 0);
                //    Debug.Log("조정중");
                //}

                break;

            case TurretState.Attack:
                if (attackTarget == null)
                {
                    turretState = TurretState.Idle;
                    break;
                }


                if (attackTarget != null)
                {
                    Attack(attackTarget.GetComponent<CombatTarget>());
                    OnIsAttack?.Invoke();
                }
                //Attack(attackTarget);
                //OnIsAttack?.Invoke();
                break;
        }
    }

    private void UpdateTargeting(float deltaTime)
    {
        using var marker = UpdateTargetingMarker.Auto();
        priorityRefreshElapsed += deltaTime;
        if (priorityRefreshElapsed >= Mathf.Max(0.01f, priorityRefreshInterval))
        {
            priorityRefreshElapsed = 0f;
            attackTarget = RefreshCandidates();
            return;
        }

        // 갱신 주기 사이에는 유효한 타겟을 유지한다(더 가까운 적이 들어와도 다음 갱신까지 바꾸지 않는다).
        if (IsValidTarget(attackTarget)) return;
        // 타겟이 없거나 무효해졌으면 다음 갱신을 기다리지 않고 바로 가장 가까운 후보를 다시 찾는다.
        attackTarget = RefreshCandidates();
    }

    private bool IsValidTarget(GameObject target)
    {
        if (target == null) return false;
        CombatTarget combatTarget = target.GetComponent<CombatTarget>();
        return combatTarget != null && !combatTarget.IsDead && combatTarget.isActiveAndEnabled &&
               detectedColliders.ContainsKey(combatTarget);
    }

    private void OnTriggerEnter(Collider other)
    {
        RegisterCandidate(other);
    }

    private void OnTriggerStay(Collider other)
    {
        // Recover overlaps after this component or a collider is re-enabled.
        RegisterCandidate(other);
    }

    private void RegisterCandidate(Collider other)
    {
        using var marker = RegisterMarker.Auto();
        if (!isActiveAndEnabled) return;
        // 보스도 후보가 되도록 Enemy 타입·"Enemy" 태그 대신 공통 기반(CombatTarget)으로 찾는다.
        CombatTarget enemy = other.GetComponentInParent<CombatTarget>();
        if (enemy == null || enemy.IsDead ||
            !enemy.isActiveAndEnabled) return;

        if (!detectedColliders.TryGetValue(enemy, out HashSet<Collider> colliders))
        {
            colliders = new HashSet<Collider>();
            detectedColliders.Add(enemy, colliders);
            enemy.AddDeathListener(DeathHandler);
        }
        colliders.Add(other);
    }

    private void OnTriggerExit(Collider other)
    {
        CombatTarget enemy = other.GetComponentInParent<CombatTarget>();
        if (enemy == null || !detectedColliders.TryGetValue(enemy, out HashSet<Collider> colliders)) return;
        colliders.Remove(other);
        if (colliders.Count == 0) RemoveCandidate(enemy);
    }

    // 적 종류와 관계없이 대상의 조준점으로 돌아 쏜다. 예전에는 태그로 보스/일반 적을 나눴지만 보스는 후보가 되지 못했다.
    private void Attack(CombatTarget target)
    {
        if (target == null) return;
        Vector3 direction = target.AimPoint.position - transform.position;
        if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion lookRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRotation, Time.deltaTime * 5f);
        }
        currentRateOfFire += Time.deltaTime;

        if (currentRateOfFire >= rateOfFire)
        {
            Fire();
            currentRateOfFire = 0;
        }
    }

    private void Fire()
    {
        GameObject currentBullet = Instantiate(bulletPrefab, firePos.position, firePos.rotation);
        Bullet bullet = currentBullet.GetComponent<Bullet>();
        if (bullet != null)
            bullet.Damage = drone != null && drone.Owner != null ? drone.Owner.BulletDamage : defaultDamage;
        Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
        rb.AddForce(firePos.forward * 2f, ForceMode.Impulse);
    }

    // 후보 하나를 뺀다(범위 이탈·사망·무효). 사망 알림 구독도 함께 푼다.
    private void RemoveCandidate(CombatTarget enemy)
    {
        using var marker = RemoveMarker.Auto();
        // Unity's destroyed objects still have managed references usable as dictionary keys.
        if (ReferenceEquals(enemy, null) || !detectedColliders.Remove(enemy)) return;
        if (enemy != null) enemy.RemoveDeathListener(DeathHandler);
        // 파괴된 대상을 가리키던 참조도 함께 비운다(Unity의 null 비교).
        if (attackTarget == null || (enemy != null && attackTarget == enemy.gameObject))
            attackTarget = null;
    }

    // 죽었거나 꺼진 후보와 꺼진 콜라이더를 정리하면서 가장 가까운 후보를 고른다: O(n + 콜라이더 수), 위치는 후보마다 한 번만 읽는다.
    private GameObject RefreshCandidates()
    {
        using var marker = RefreshMarker.Auto();
        CombatTarget nearest = null;
        float nearestSqrDistance = float.PositiveInfinity;
        Vector3 origin = transform.position;
        foreach (KeyValuePair<CombatTarget, HashSet<Collider>> pair in detectedColliders)
        {
            CombatTarget enemy = pair.Key;
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled)
            {
                staleCandidates.Add(enemy);
                continue;
            }
            HashSet<Collider> colliders = pair.Value;
            colliders.RemoveWhere(collider => collider == null || !collider.enabled ||
                !collider.gameObject.activeInHierarchy);
            if (colliders.Count == 0)
            {
                staleCandidates.Add(enemy);
                continue;
            }
            float sqrDistance = (enemy.transform.position - origin).sqrMagnitude;
            if (sqrDistance < nearestSqrDistance)
            {
                nearestSqrDistance = sqrDistance;
                nearest = enemy;
            }
        }
        for (int i = 0; i < staleCandidates.Count; i++) RemoveCandidate(staleCandidates[i]);
        staleCandidates.Clear();
        return nearest != null ? nearest.gameObject : null;
    }

    private void OnDisable()
    {
        foreach (CombatTarget enemy in detectedColliders.Keys)
            if (enemy != null) enemy.RemoveDeathListener(DeathHandler);
        detectedColliders.Clear();
        priorityRefreshElapsed = 0f;
        attackTarget = null;
        turretState = TurretState.Idle;
    }

    private void OnDestroy()
    {
        if (drone != null) drone.OnPlayerTooFar -= HandleDroneTooFar;
    }

    void SmoothRotateToZeroXZ()
    {
        Quaternion currentRotation = transform.rotation;
        Quaternion targetRotation = Quaternion.Euler(0, currentRotation.eulerAngles.y, 0);
        transform.rotation = Quaternion.Lerp(currentRotation, targetRotation, Time.deltaTime * 300f);

        //float currentY = transform.rotation.eulerAngles.y;
        //float targetY = originalRotation.eulerAngles.y;

        //Quaternion current = transform.rotation;
        //Quaternion target = Quaternion.Euler(0f, targetY, 0f); // y축만 맞추기

        //transform.rotation = Quaternion.RotateTowards(current, target, Time.deltaTime * 100f);
    }

    void RotateAroundYAxis()
    {
        transform.Rotate(0, 50f * Time.deltaTime, 0, Space.World);
    }

    private void HandleDroneTooFar()
    {
        attackTarget = null;
        turretState = TurretState.Idle;
    }
}
