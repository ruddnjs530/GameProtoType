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

    private int queueMaxSize = 50;
    private CombatTarget[] priorityQueue = new CombatTarget[50];
    private int currentQueueCount = 0;
    private readonly Dictionary<CombatTarget, int> heapIndex = new Dictionary<CombatTarget, int>();
    [SerializeField, Min(0.01f)] private float priorityRefreshInterval = 0.5f;
    private float priorityRefreshElapsed;
    private readonly Dictionary<CombatTarget, HashSet<Collider>> detectedColliders =
        new Dictionary<CombatTarget, HashSet<Collider>>();
    // 사망 알림 구독·해제에 같은 대리자 인스턴스를 써야 해제가 되므로 한 번 만들어 재사용한다.
    private System.Action<CombatTarget> deathHandler;
    private System.Action<CombatTarget> DeathHandler => deathHandler ??= RemovePriorityQueueElements;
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
        bool refreshed = priorityRefreshElapsed >= Mathf.Max(0.01f, priorityRefreshInterval);
        if (refreshed)
        {
            priorityRefreshElapsed = 0f;
            RefreshPriorityQueue();
        }

        if (attackTarget != null)
        {
            CombatTarget target = attackTarget.GetComponent<CombatTarget>();
            if (target == null || target.IsDead || !target.isActiveAndEnabled)
            {
                if (!ReferenceEquals(target, null)) RemovePriorityQueueElements(target);
                attackTarget = null;
            }
        }

        // Keep a valid target between refreshes, even when a closer enemy arrives.
        if (!refreshed && attackTarget != null) return;
        attackTarget = null;
        if (currentQueueCount == 0) return;
        CombatTarget candidate = priorityQueue[0];
        if (candidate == null || candidate.IsDead || !candidate.isActiveAndEnabled)
        {
            // Bound cleanup to one stale root per frame; periodic cleanup handles the rest.
            RemovePriorityQueueElements(candidate);
            return;
        }
        attackTarget = candidate.gameObject;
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
            PriorityQueueEnqueue(enemy);
        }
        colliders.Add(other);
    }

    private void OnTriggerExit(Collider other)
    {
        CombatTarget enemy = other.GetComponentInParent<CombatTarget>();
        if (enemy == null || !detectedColliders.TryGetValue(enemy, out HashSet<Collider> colliders)) return;
        colliders.Remove(other);
        if (colliders.Count == 0) RemovePriorityQueueElements(enemy);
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

    private void PriorityQueueEnqueue(CombatTarget enemy)
    {
        if (heapIndex.ContainsKey(enemy)) return;

        if (currentQueueCount >= queueMaxSize)
        {
            queueMaxSize *= 2;
            CombatTarget[] newQueue = new CombatTarget[queueMaxSize];
            System.Array.Copy(priorityQueue, newQueue, currentQueueCount);
            priorityQueue = newQueue;
        }

        priorityQueue[currentQueueCount] = enemy;
        heapIndex.Add(enemy, currentQueueCount);
        currentQueueCount++;
        SiftUp(currentQueueCount - 1);
    }

    private void SiftUp(int currentIndex)
    {
        while (currentIndex > 0)
        {
            int parentIndex = (currentIndex - 1) / 2;
            if (GetSquaredDistance(priorityQueue[parentIndex]) > GetSquaredDistance(priorityQueue[currentIndex]))
            {
                Swap(currentIndex, parentIndex);
                currentIndex = parentIndex;
            }
            else
            {
                break;
            }
        }
    }

    private float GetSquaredDistance(CombatTarget enemy)
    {
        return enemy == null ? float.PositiveInfinity :
            (enemy.transform.position - transform.position).sqrMagnitude;
    }

    private void Heapify(int currentIndex)
    {
        int lastIndex = currentQueueCount - 1;
        while (true)
        {
            int leftIndex = 2 * currentIndex + 1;
            int rightIndex = 2 * currentIndex + 2;
            int smallestIndex = currentIndex;
            if (leftIndex <= lastIndex && GetSquaredDistance(priorityQueue[leftIndex]) < GetSquaredDistance(priorityQueue[smallestIndex]))
                smallestIndex = leftIndex;
            if (rightIndex <= lastIndex && GetSquaredDistance(priorityQueue[rightIndex]) < GetSquaredDistance(priorityQueue[smallestIndex]))
                smallestIndex = rightIndex;
            if (smallestIndex == currentIndex) break;
            Swap(currentIndex, smallestIndex);
            currentIndex = smallestIndex;
        }
    }

    private void Swap(int index1, int index2)
    {
        CombatTarget temp = priorityQueue[index1];
        priorityQueue[index1] = priorityQueue[index2];
        priorityQueue[index2] = temp;
        heapIndex[priorityQueue[index1]] = index1;
        heapIndex[priorityQueue[index2]] = index2;
    }

    private void RemovePriorityQueueElements(CombatTarget targetEnemy)
    {
        using var marker = RemoveMarker.Auto();
        // Unity's destroyed objects still have managed references usable as dictionary keys.
        if (ReferenceEquals(targetEnemy, null) || !heapIndex.TryGetValue(targetEnemy, out int index)) return;
        RemoveCandidateAt(index);
        if (index >= currentQueueCount) return;
        int parentIndex = (index - 1) / 2;
        if (index > 0 && GetSquaredDistance(priorityQueue[index]) < GetSquaredDistance(priorityQueue[parentIndex]))
            SiftUp(index);
        else
            Heapify(index);
    }

    private void RemoveCandidateAt(int index)
    {
        CombatTarget enemy = priorityQueue[index];
        if (enemy != null)
        {
            enemy.RemoveDeathListener(DeathHandler);
        }
        detectedColliders.Remove(enemy);
        heapIndex.Remove(enemy);
        if (enemy == null || attackTarget == enemy.gameObject)
            attackTarget = null;
        currentQueueCount--;
        priorityQueue[index] = priorityQueue[currentQueueCount];
        priorityQueue[currentQueueCount] = null;
        if (index < currentQueueCount) heapIndex[priorityQueue[index]] = index;
    }

    private void RefreshPriorityQueue()
    {
        using var marker = RefreshMarker.Auto();
        // Compact without per-removal sifting, then rebuild once: O(n + collider count).
        for (int i = 0; i < currentQueueCount;)
        {
            CombatTarget enemy = priorityQueue[i];
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled)
            {
                RemoveCandidateAt(i);
                continue;
            }
            HashSet<Collider> colliders = detectedColliders[enemy];
            colliders.RemoveWhere(collider => collider == null || !collider.enabled ||
                !collider.gameObject.activeInHierarchy);
            if (colliders.Count == 0)
            {
                RemoveCandidateAt(i);
                continue;
            }
            i++;
        }
        RebuildHeap();
    }

    private void RebuildHeap()
    {
        // Movement can invalidate ordering between refreshes. Local edits compare live
        // distances but only this bottom-up rebuild restores the entire minimum heap.
        int lastParentIndex = currentQueueCount / 2 - 1;
        for (int i = lastParentIndex; i >= 0; i--)
        {
            Heapify(i);
        }
    }

    private void OnDisable()
    {
        while (currentQueueCount > 0) RemoveCandidateAt(currentQueueCount - 1);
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
