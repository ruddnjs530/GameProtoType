using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

// Hit: 피격 경직. 기존 값의 순서를 바꾸지 않도록 끝에 추가한다.
public enum EnemyState { Idle, SimpleMove, Chase, Attack, Die, Hit }

public struct EnemyData
{
    public Transform Transform { get; set; }
    public int EnemyDataID { get; set; }

    public EnemyData(Transform transform, int enemyID)
    {
        this.Transform = transform;
        this.EnemyDataID = enemyID;
    }

    public float GetDistance(Vector3 targetPosition)
    {
        return Vector3.Distance(targetPosition, Transform.position);
    }
}

public class Enemy : CombatTarget
{ 
    [Header("Movement Settings")]
    [SerializeField] protected float walkSpeed = 1f; // 걷기 속도
    [SerializeField] protected float chaseSpeed = 6f; // 추격 속도
    [SerializeField] protected float roamRange = 180.0f; // 배회 범위(스폰 지점 기준 반지름)
    [SerializeField] protected float roamSampleDistance = 5f; // 고른 점에서 이 거리 안의 NavMesh 위치를 찾는다
    [SerializeField] protected int roamPickAttempts = 5; // NavMesh 위 점을 못 찾으면 다시 고르는 횟수
    [SerializeField] protected float moveInterval = 1.0f; // 이동 간격
    [SerializeField] protected float rotationSpeed = 3f; // 회전 속도

    protected NavMeshAgent agent;
    protected Transform agentTarget;
    protected Vector3 destination;

    public float MaxHP { get; set; } = 100; // 최대 체력
    [Header("Stats")]
    [SerializeField] protected float currentHP = 100; // 현재 체력
    public int EnemyID { get; set; } // 적 ID
    public override bool IsDead => currentHP <= 0 || enemyState == EnemyState.Die;

    // 감지는 트리거 대신 거리로 판정한다(EnemySenses 참고). 앞쪽은 멀리, 옆·뒤는 가까이에서만 알아챈다.
    [Header("Senses")]
    [SerializeField] protected float viewDistance = 15f; // 앞쪽 시야 거리
    [SerializeField] protected float viewAngle = 140f; // 시야각(전체 각도)
    [SerializeField] protected float nearRadius = 5f; // 방향과 관계없이 알아채는 거리
    [SerializeField] protected float loseDistance = 20f; // 쫓던 대상을 놓치는 거리(시야 거리보다 길게)
    [SerializeField] protected float attackRange = 4.5f; // 공격을 시작하는 거리
    [SerializeField] protected float attackRangeMargin = 0.5f; // 공격 중이면 이만큼 더 멀어져야 공격을 멈춘다
    [SerializeField] protected float senseInterval = 0.2f; // 새 대상을 찾는 주기(매 프레임 찾을 필요는 없다)
    [SerializeField] private LayerMask playerMask; // 비어 있으면 Player 레이어를 쓴다
    [SerializeField] protected float aggroDuration = 5f; // 맞은 뒤 거리와 관계없이 쫓는 시간(다시 맞으면 연장)
    [SerializeField] protected float bodyTurnSpeed = 8f; // 추적·배회 중 몸을 돌리는 빠르기
    // 맞으면 이 시간 동안 멈칫한다.
    [SerializeField] protected float hitStunDuration = 0.2f;
    // 경직이 끝난 뒤 이 시간 동안은 다시 경직되지 않는다. 연사(0.12초 간격)로 계속 맞혀도 완전히 멈추지 않고
    // 다가오게 하기 위함이다(기본값이면 1초 중 0.2초만 멈춤). 0이면 맞을 때마다 멈춘다.
    [SerializeField] protected float hitStunCooldown = 0.8f;

    // 피격되면 시야와 관계없이 이 거리 안의 플레이어를 대상으로 삼는다(뒤에서 맞아도 반격하도록).
    protected float AlertDistance => loseDistance;

    protected Player targetPlayer;
    // 마지막으로 이 적을 쏜 플레이어. 처치 보상을 줄 대상이다(멀티플레이에서 막타를 친 플레이어가 받도록).
    private Player lastAttacker;
    protected bool inAttackRange;
    private float nextSenseTime;
    private float aggroUntil;
    private float hitStunUntil;
    private float hitStunImmuneUntil;
    private static readonly Collider[] senseBuffer = new Collider[8];

    [Header("Combat Settings")]
    [SerializeField] public float attackTimer = 0.0f;
    protected float attackRate = 2.0f; // 공격 주기

    protected EnemyState enemyState; // 적 상태
    float currentTime = 0f;

    protected AnimatorStateInfo animatorStateInfo;
    protected Coroutine attackCoroutine = null;

    [Header("References")]
    [SerializeField] private GameObject textObject; // 텍스트 오브젝트 (용도 확인 필요)
    [SerializeField] protected Slider hpBar; // 체력바 UI
    [SerializeField] protected Transform enemyBody; // 적 모델
    public Transform EnemyBody { get { return enemyBody; } }
    public override Transform AimPoint => enemyBody != null ? enemyBody : transform;

    protected Animator anim; // 애니메이터

    public delegate void EnemyDied(Enemy enemy);
    public event EnemyDied OnEnemyDied; // 사망 이벤트

    private HealthBar healthBar; // 체력바 스크립트
    private Coroutine currentCoroutine;

    // 배회의 중심. 월드 원점이 아니라 생성된 위치를 기준으로 돌아다닌다.
    private Vector3 spawnPosition;
    private System.Random roamRandom;

    /// <summary>배회 난수 시드. 스포너가 생성 직후(Start 전) 넣으면 같은 시드에서 같은 경로를 고른다.</summary>
    public void SetRoamSeed(int seed) { roamRandom = new System.Random(seed); }

    // Start is called before the first frame update
    protected virtual void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        anim = GetComponent<Animator>();
        enemyState = EnemyState.Idle;

        spawnPosition = transform.position;
        // 시드를 받지 않았으면 Unity 난수에서 시드를 만든다(기존처럼 적마다 다른 경로).
        if (roamRandom == null) roamRandom = new System.Random(Random.Range(int.MinValue, int.MaxValue));

        healthBar = new HealthBar(hpBar, MaxHP, true);
        healthBar.Hide();

        if (playerMask == 0) playerMask = LayerMask.GetMask("Player");
        // 적이 한꺼번에 생성되어도 같은 프레임에 몰려서 찾지 않도록 첫 탐색 시점을 ID로 나눈다(랜덤 대신 결정적인 값).
        nextSenseTime = Time.time + (Mathf.Abs(EnemyID) % 5) * (senseInterval / 5f);
    }

    /// <summary>
    /// 대상 유지·해제, 새 대상 탐색, 공격 범위를 갱신한다. 상태 머신은 이 결과만 읽는다.
    /// </summary>
    private void UpdateSenses()
    {
        if (targetPlayer != null)
        {
            // 대상이 죽었거나(파괴 포함) 너무 멀어지면 놓친다. 트리거와 달리 Exit 이벤트를 기다리지 않는다.
            if (!targetPlayer.IsAlive || !EnemySenses.ShouldKeepTarget(transform.position, targetPlayer.transform.position, loseDistance, Time.time, aggroUntil))
                ClearTarget();
        }

        if (targetPlayer == null && Time.time >= nextSenseTime)
        {
            nextSenseTime = Time.time + senseInterval;
            Player found = FindPlayer(Mathf.Max(viewDistance, nearRadius), true);
            if (found != null) SetTarget(found);
        }

        inAttackRange = targetPlayer != null &&
            EnemySenses.IsInAttackRange(transform.position, targetPlayer.transform.position, attackRange, enemyState == EnemyState.Attack, attackRangeMargin);
    }

    /// <summary>
    /// radius 안의 살아 있는 플레이어 중 가장 가까운 대상을 찾는다. useSight가 true면 시야·근접 조건을 적용한다.
    /// 플레이어가 여럿이어도(멀티플레이) 가장 가까운 대상을 고른다.
    /// </summary>
    private Player FindPlayer(float radius, bool useSight)
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, radius, senseBuffer, playerMask, QueryTriggerInteraction.Ignore);
        Player nearest = null;
        float nearestDistance = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Player player = senseBuffer[i].GetComponentInParent<Player>();
            if (player == null || !player.IsAlive) continue;

            Vector3 target = player.transform.position;
            if (useSight && !EnemySenses.CanDetect(transform.position, transform.forward, target, viewDistance, viewAngle, nearRadius)) continue;

            float distance = EnemySenses.HorizontalDistance(transform.position, target);
            if (distance > radius) continue; // OverlapSphere는 3D 거리라 수평 거리로 다시 거른다
            if (distance < nearestDistance)
            {
                nearest = player;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    private void SetTarget(Player player)
    {
        targetPlayer = player;
        agentTarget = player.transform;
    }

    private void ClearTarget()
    {
        targetPlayer = null;
        agentTarget = null;
    }

    // Update is called once per frame
    protected virtual void Update()
    {
        if (enemyState != EnemyState.Die) UpdateSenses();

        switch (enemyState)
        {
            case EnemyState.Idle:
                if (currentHP <= 0)
                {
                    enemyState = EnemyState.Die;
                    break;
                }
                else if (targetPlayer != null)
                {
                    enemyState = EnemyState.Chase;
                    break;
                }
                else if (currentTime >= moveInterval)
                {
                    enemyState = EnemyState.SimpleMove;
                    break;
                }
                currentTime += Time.deltaTime;

                break;

            case EnemyState.SimpleMove:
                if (currentHP <= 0)
                {
                    enemyState = EnemyState.Die;
                    break;
                }
                else if (targetPlayer != null)
                {
                    enemyState = EnemyState.Chase;
                    break;
                }
                else if (currentTime == 0)
                {
                    enemyState = EnemyState.Idle;
                    break;
                }

                ReSetDestination();
                SimpleMove();
                currentTime = 0;

                break;

            case EnemyState.Chase:
                if (currentHP <= 0) enemyState = EnemyState.Die;
                else if (inAttackRange)
                {
                    anim.SetBool("Chase", false);
                    agent.isStopped = true;
                    enemyState = EnemyState.Attack;
                    break;
                }
                else if (targetPlayer == null)
                {
                    anim.SetBool("Chase", false);
                    enemyState = EnemyState.Idle;
                    break;
                }
                currentTime = 0;
                Chase();
                break;

            case EnemyState.Attack:
                if (currentHP <= 0)
                {
                    enemyState = EnemyState.Die;
                    break;
                }
                else if (!inAttackRange)
                {
                    // 대상이 공격 범위만 벗어났으면 바로 다시 쫓고, 놓쳤으면 Idle로 돌아간다.
                    agent.isStopped = false;
                    anim.ResetTrigger("Attack");
                    enemyState = targetPlayer != null ? EnemyState.Chase : EnemyState.Idle;
                    break;
                }
                Attack();
                //if (attackCoroutine == null)
                //{
                //    anim.SetTrigger("Attack");
                //    LookAt(agentTarget);

                //    attackCoroutine = StartCoroutine(Attack());
                //}

                break;

            case EnemyState.Hit:
                if (currentHP <= 0)
                {
                    enemyState = EnemyState.Die;
                    break;
                }
                if (Time.time >= hitStunUntil)
                {
                    // 경직이 끝나면 대상이 있으면 추적(공격 범위면 Chase에서 바로 Attack으로), 없으면 Idle
                    agent.isStopped = false;
                    enemyState = targetPlayer != null ? EnemyState.Chase : EnemyState.Idle;
                }
                break;

            case EnemyState.Die:
                Die();
                break;
        }

        UpdateBodyFacing();

        if (hpBar != null)
        {
            hpBar.value = currentHP / MaxHP;
        }
    }

    /// <summary>
    /// 몸(enemyBody) 방향. 루트는 NavMeshAgent가 이동 방향으로 돌리고, 몸은 루트의 자식이다.
    /// - 대상이 있으면(추적 중) 대상 쪽으로 수평 회전만 한다. 예전에는 공격할 때만 돌아봤다.
    /// - 대상이 없으면 루트(이동 방향)에 맞춘다. 예전에는 공격 때 돌린 각도가 남아 다른 방향을 본 채 이동했다.
    /// - 공격 중에는 각 적의 Attack()에서 LookAt으로 조준한다(비행 적은 아래를 내려다봐야 탄이 맞는다).
    /// </summary>
    private void UpdateBodyFacing()
    {
        if (enemyBody == null || enemyState == EnemyState.Attack || enemyState == EnemyState.Die) return;

        Quaternion goal;
        if (agentTarget != null)
        {
            Vector3 direction = agentTarget.position - enemyBody.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            goal = Quaternion.LookRotation(direction);
        }
        else
        {
            goal = transform.rotation; // 몸의 기본 로컬 회전은 (0,0,0)이라 루트와 같은 방향
        }
        enemyBody.rotation = Quaternion.Slerp(enemyBody.rotation, goal, Time.deltaTime * bodyTurnSpeed);
    }

    public override void AddDeathListener(System.Action<CombatTarget> listener) { OnEnemyDied += new EnemyDied(listener); }
    public override void RemoveDeathListener(System.Action<CombatTarget> listener) { OnEnemyDied -= new EnemyDied(listener); }

    /// <param name="info">Attacker는 쏜 플레이어(터렛·드론처럼 모르면 null), Direction은 공격이 날아온 방향.</param>
    public override void TakeDamage(DamageInfo info)
    {
        Player attacker = info.Attacker;
        if (currentHP <= 0)
        {
            enemyState = EnemyState.Die;
            return;
        }

        currentHP -= info.Amount;
        if (attacker != null) lastAttacker = attacker;
        // 맞은 방향을 바라본다. 예전에는 탄환이 TakeDamage 뒤에 LookAtDirection을 따로 불렀다.
        if (info.Direction.sqrMagnitude > 0.0001f) LookAtDirection(-info.Direction);

        anim.SetTrigger("GetHit");
        if (hpBar != null)
        {
            if (currentCoroutine != null) StopCoroutine(currentCoroutine);
            currentCoroutine = StartCoroutine(healthBar.ShowAndHide()); // 오타 수정: ShwoAndHide -> ShowAndHide
        }

        if (currentHP <= 0) return;

        EnterHitStun();

        if (attacker != null && attacker.IsAlive)
        {
            // 쏜 플레이어를 거리와 관계없이 대상으로 삼는다. 예전에는 놓치는 거리 안의 플레이어만 찾아서,
            // 그보다 멀리서 쏘면 몸만 돌렸다가 배회하며 원래 방향으로 돌아갔다.
            if (targetPlayer == null || targetPlayer == attacker)
            {
                SetTarget(attacker);
                aggroUntil = Time.time + aggroDuration;
            }
        }
        else if (targetPlayer == null)
        {
            // 터렛·드론에 맞은 경우처럼 쏜 대상을 모르면 주변의 가장 가까운 플레이어에게 반응한다.
            Player nearby = FindPlayer(AlertDistance, false);
            if (nearby != null) SetTarget(nearby);
        }
    }

    /// <summary>
    /// 피격 경직. 상태로 두어 Idle·배회·추적·공격 어디서 맞아도 한 곳에서 멈추고 복귀한다(각 상태에 플래그 검사를 넣지 않기 위함).
    /// </summary>
    private void EnterHitStun()
    {
        if (enemyState == EnemyState.Die || hitStunDuration <= 0f) return;
        // 경직 중이거나 면역 시간에는 무시한다. 경직 중에 맞을 때마다 연장하면 연사로 계속 묶여 버린다.
        if (enemyState == EnemyState.Hit || Time.time < hitStunImmuneUntil) return;

        hitStunUntil = Time.time + hitStunDuration;
        hitStunImmuneUntil = hitStunUntil + hitStunCooldown;

        agent.isStopped = true;
        agent.velocity = Vector3.zero; // isStopped만으로는 감속하며 미끄러진다
        anim.SetBool("Chase", false);
        anim.ResetTrigger("Attack");
        enemyState = EnemyState.Hit;
    }

    // 스폰 지점 주변에서 NavMesh 위의 점을 고른다. 못 찾으면 제자리에 머문다(NavMesh 밖 목적지로 경로 계산이 실패하지 않게).
    private void ReSetDestination()
    {
        for (int i = 0; i < roamPickAttempts; i++)
        {
            Vector3 candidate = EnemyRoaming.PickPointInRadius(spawnPosition, roamRange, roamRandom);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, roamSampleDistance, agent.areaMask))
            {
                destination = hit.position;
                return;
            }
        }
        destination = transform.position;
    }

    private void SimpleMove()
    {
        agent.SetDestination(destination);
        agent.speed = walkSpeed;
    }

    protected virtual void Chase()
    {
        if (agentTarget == null) return;
        destination = agentTarget.position;
        agent.SetDestination(destination);
        agent.speed = chaseSpeed;
        anim.SetBool("Chase", true);
    }

    //protected abstract IEnumerator Attack();

    protected virtual void Attack()
    {
        anim.SetTrigger("Attack");
    }

    protected void LookAt(Transform target)
    {
        Vector3 direction = target.position - enemyBody.position;
        Quaternion lookRotation = Quaternion.LookRotation(direction.normalized);
        enemyBody.rotation = Quaternion.Slerp(enemyBody.rotation, lookRotation, Time.deltaTime * rotationSpeed);
    }

    /// <summary>
    /// 처치 보상. 마지막으로 쏜 플레이어 → 쫓던 플레이어 → 로컬 플레이어 순으로 받을 대상을 정한다.
    /// 터렛·드론만으로 처치하면 쏜 플레이어를 모르므로 뒤의 순서로 넘어간다(예전에는 항상 전역 돈에 더했다).
    /// </summary>
    protected void GiveReward(int amount)
    {
        Player receiver = lastAttacker != null ? lastAttacker : targetPlayer;
        if (receiver == null && GameManager.Instance != null) receiver = GameManager.Instance.Player;
        if (receiver != null) receiver.AddMoney(amount);
    }

    protected virtual void Die()
    {
        anim.SetBool("Die", true);

        OnEnemyDied?.Invoke(this);
        Destroy(gameObject);
    }

    // 트리거 콜라이더를 없애 씬에서 범위가 보이지 않으므로, 선택했을 때 감지·놓침·공격 범위를 그려 조정할 수 있게 한다.
    private void OnDrawGizmosSelected()
    {
        Vector3 center = transform.position;
        Vector3 forward = transform.forward; forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        // 시야(부채꼴)
        Gizmos.color = Color.yellow;
        float half = viewAngle * 0.5f;
        Vector3 prev = center + Quaternion.Euler(0f, -half, 0f) * forward * viewDistance;
        Gizmos.DrawLine(center, prev);
        const int segments = 24;
        for (int i = 1; i <= segments; i++)
        {
            float angle = -half + viewAngle * i / segments;
            Vector3 next = center + Quaternion.Euler(0f, angle, 0f) * forward * viewDistance;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
        Gizmos.DrawLine(center, prev);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(center, nearRadius); // 근접 감지
        Gizmos.color = Color.gray;
        Gizmos.DrawWireSphere(center, loseDistance); // 놓치는 거리
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(center, attackRange); // 공격 거리
    }

    public void LookAtDirection(Vector3 direction)
    {
        Quaternion lookRotation = Quaternion.LookRotation(direction);
        transform.rotation = lookRotation;
        // 예전에는 여기서 상태를 Chase로 바꿨지만 대상이 없어 쫓지 못했다(사망 상태를 덮어쓸 수도 있었다).
        // 추적 여부는 TakeDamage에서 대상을 정하고 상태 머신이 판단한다.
    }
}

