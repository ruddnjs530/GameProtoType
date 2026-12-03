using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 나무·덤불·바위·식물 같은 소품을 시드 기반으로 지형 위에 흩뿌린다.
///
/// 흐름: PropScatterPlanner가 후보 위치(XZ)를 뽑음 → 이 컴포넌트가 위에서 아래로 레이를 쏴 지면을 찾고
///       경사·높이·금지 구역·다른 오브젝트와의 겹침을 검사 → 통과하면 프리팹을 생성.
///
/// 설계 메모:
///  - 지면 판정은 레이어가 아니라 groundRoots(지형 루트 Transform) 소속인지로 한다.
///    현재 지형이 Default 레이어라 레이어로는 상자·벽과 구분되지 않기 때문이다.
///  - 원본 프리팹은 건드리지 않는다. 막는 소품(나무·큰 바위)은 생성한 인스턴스에만
///    충돌체와 NavMeshObstacle(Carve)을 붙여 플레이어·탄환·적 길찾기에 반영한다.
///  - 같은 시드면 같은 배치가 나온다(랜덤 맵·멀티플레이 동기화 대비). useRandomSeed가 켜져 있으면
///    매번 새 시드를 쓰고, 재현할 수 있도록 사용한 시드를 로그로 남긴다.
/// </summary>
public class PropScatter : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        [Tooltip("인스펙터 구분용 이름")] public string label = "Props";
        [Tooltip("이 중 하나를 무작위로 고른다")] public GameObject[] variants;
        [Min(0)] public int count = 10;
        [Tooltip("다른 소품과 띄울 반지름(m). 나무처럼 큰 것은 크게")] [Min(0.1f)] public float footprintRadius = 2f;
        public Vector2 scaleRange = new Vector2(0.85f, 1.15f);
        [Tooltip("이보다 가파른 곳에는 놓지 않음(도)")] [Range(0f, 90f)] public float maxSlopeAngle = 25f;
        [Tooltip("0 = 항상 똑바로 섬(나무), 1 = 지면 기울기에 완전히 맞춤(풀·작은 식물)")] [Range(0f, 1f)] public float alignToNormal = 0f;
        [Tooltip("경사면에서 뿌리가 뜨지 않도록 땅속으로 묻는 깊이(m)")] public float sinkDepth = 0.1f;

        [Header("막는 소품 (나무 줄기·큰 바위)")]
        [Tooltip("켜면 플레이어·탄환이 막히고 적 길찾기가 피해 간다")] public bool blocksMovement;
        [Tooltip("프리팹 기준 반지름. 프리팹에 충돌체가 없을 때 이 크기의 캡슐을 붙인다")] public float obstacleRadius = 0.5f;
        [Tooltip("프리팹 기준 높이")] public float obstacleHeight = 4f;
    }

    /// <summary>
    /// 새로 만들지 않고 씬에 이미 있는 오브젝트(아이템 상자 등)를 시드 기반 위치로 옮기는 그룹.
    /// 소품보다 먼저 자리를 잡으므로 나무·바위가 자동으로 이 오브젝트들을 피한다.
    /// </summary>
    [Serializable]
    public class RelocateGroup
    {
        [Tooltip("인스펙터 구분용 이름")] public string label = "Item Boxes";
        [Tooltip("옮길 오브젝트들. 실행 중 파괴된 것(구매한 상자)은 건너뛴다")] public Transform[] targets;
        [Tooltip("다른 소품과 띄울 반지름(m)")] [Min(0.1f)] public float footprintRadius = 2.5f;
        [Tooltip("같은 그룹끼리 최소 거리(m). 상자가 한곳에 몰리지 않게")] [Min(0f)] public float minDistanceBetween = 20f;
        [Range(0f, 90f)] public float maxSlopeAngle = 15f;
        [Tooltip("켜면 NavMesh(걸어갈 수 있는 바닥) 근처에만 놓는다")] public bool requireNavMesh = true;
        [Tooltip("지정하면 이 위치(플레이어 시작점)에서 NavMesh 경로가 끝까지 이어지는 곳에만 놓는다. 끊긴 언덕·외곽에 놓여 못 가는 상자를 막기 위함")]
        public Transform reachableFrom;
        public bool randomYaw = true;
    }

    [Serializable]
    public struct ExclusionZone
    {
        [Tooltip("포탈·신전·상자·스폰 지점 등 비워 둘 곳")] public Transform target;
        [Min(0f)] public float radius;
    }

    [Header("시드")]
    [SerializeField] private bool useRandomSeed = true;
    [SerializeField] private int seed = 12345;
    [SerializeField] private bool generateOnAwake = true;

    [Header("영역 (이 오브젝트 위치가 중심)")]
    [SerializeField] private Vector2 areaSize = new Vector2(150f, 150f);
    [Tooltip("이 오브젝트 높이 기준으로 허용하는 지면 높이 범위. 외곽 산 꼭대기를 제외하는 데 쓴다")]
    [SerializeField] private Vector2 heightRange = new Vector2(-4f, 6f);
    [SerializeField] private float raycastHeight = 80f;

    [Header("지면과 장애물")]
    [Tooltip("이 Transform 아래의 충돌체만 지면으로 인정한다")]
    [SerializeField] private Transform[] groundRoots;
    [Tooltip("지면이 아닌 충돌체(상자·벽·신전)와 이 거리 안이면 놓지 않음")]
    [SerializeField] private float colliderClearance = 1f;
    [SerializeField] private ExclusionZone[] exclusionZones;

    [Header("옮길 기존 오브젝트 (소품보다 먼저 배치)")]
    [SerializeField] private RelocateGroup[] relocateGroups;

    [Header("소품 (위에 있는 항목부터 자리를 잡는다)")]
    [SerializeField] private Entry[] entries;
    [SerializeField] [Min(1)] private int attemptsPerItem = 30;

    private Transform container;
    private readonly RaycastHit[] rayHits = new RaycastHit[16];
    private readonly Collider[] overlapHits = new Collider[32];

    /// <summary>마지막 생성에 쓴 시드. 같은 배치를 재현할 때 이 값을 seed에 넣고 useRandomSeed를 끈다.</summary>
    public int LastSeed { get; private set; }
    public int PlacedCount { get; private set; }

    private void Awake()
    {
        // Awake에서 생성: 적이 Start에서 길찾기를 시작하기 전에 NavMeshObstacle이 자리 잡게 하기 위함.
        if (!generateOnAwake) return;
        Generate(useRandomSeed ? Environment.TickCount : seed);
    }

    /// <summary>시드를 지정해 다시 배치한다. 랜덤 맵 생성기나 게임 흐름 담당이 런 시드를 넘겨 호출할 수 있다.</summary>
    public void Generate(int newSeed)
    {
        Clear();
        LastSeed = newSeed;
        container = new GameObject("Generated Props").transform;
        container.SetParent(transform, false);

        var random = new System.Random(newSeed);
        PrepareRelocation();

        // Planner에는 "옮길 그룹 → 소품" 순서로 한 목록처럼 넘긴다.
        // 같은 시드·같은 난수 흐름 하나로 상자와 소품 배치가 함께 결정되고, 상자가 먼저 자리를 잡는다.
        int groupCount = relocateGroups?.Length ?? 0;
        int entryCount = entries?.Length ?? 0;
        int[] counts = new int[groupCount + entryCount];
        float[] radii = new float[groupCount + entryCount];
        for (int g = 0; g < groupCount; g++)
        {
            counts[g] = relocationTargets[g].Count;
            radii[g] = relocateGroups[g].footprintRadius;
        }
        for (int i = 0; i < entryCount; i++)
        {
            bool usable = entries[i].variants != null && entries[i].variants.Length > 0;
            counts[groupCount + i] = usable ? entries[i].count : 0;
            radii[groupCount + i] = entries[i].footprintRadius;
        }

        Vector2 center = new Vector2(transform.position.x, transform.position.z);
        var placed = PropScatterPlanner.Plan(center, areaSize, counts, radii, attemptsPerItem, random,
            (index, point) => index < groupCount
                ? TryRelocate(index, point, random)
                : TryPlace(entries[index - groupCount], point, random));

        RelocatedCount = 0;
        foreach (ScatterPlacement p in placed) if (p.entryIndex < groupCount) RelocatedCount++;
        PlacedCount = placed.Count - RelocatedCount;

        // 소품 수백 개를 하나씩 그리면 드로우콜이 크게 늘어난다. 움직이지 않으므로 같은 머티리얼끼리 묶는다.
        // (Play 중에만: 에디터에서 묶으면 메시가 합쳐진 상태로 남아 다시 생성할 때 꼬인다)
        if (Application.isPlaying) StaticBatchingUtility.Combine(container.gameObject);

        int relocationTotal = 0;
        foreach (var list in relocationTargets) relocationTotal += list.Count;
        Debug.Log($"[PropScatter] seed={newSeed}, placed={PlacedCount}, relocated={RelocatedCount}/{relocationTotal}");
    }

    // ---------- 기존 오브젝트 옮기기 ----------

    private readonly List<List<Transform>> relocationTargets = new List<List<Transform>>();
    private readonly List<List<Vector2>> relocatedPositions = new List<List<Vector2>>();
    private readonly Dictionary<Transform, float> pivotHeights = new Dictionary<Transform, float>();
    private readonly HashSet<Transform> relocating = new HashSet<Transform>();

    /// <summary>옮긴 오브젝트 수. 공간이 부족해 못 옮긴 것은 원래 자리에 남는다.</summary>
    public int RelocatedCount { get; private set; }

    private void PrepareRelocation()
    {
        relocationTargets.Clear();
        relocatedPositions.Clear();
        relocating.Clear();
        if (relocateGroups == null) return;

        foreach (RelocateGroup group in relocateGroups)
        {
            var list = new List<Transform>();
            if (group.targets != null)
                foreach (Transform t in group.targets)
                {
                    if (t == null) continue; // 이미 구매해서 파괴된 상자
                    list.Add(t);
                    relocating.Add(t);
                    // 상자 중심이 메시 바닥면에서 얼마나 위에 있는지 기억해 두고, 옮긴 뒤 바닥면이 지면에 닿게 놓는다.
                    // (중심 바로 아래 지면 높이로 재면 경사면에 놓였던 상자는 값이 틀어진다)
                    if (!pivotHeights.ContainsKey(t)) pivotHeights[t] = MeasurePivotHeight(t);
                }
            relocationTargets.Add(list);
            relocatedPositions.Add(new List<Vector2>());
        }
    }

    private bool TryRelocate(int groupIndex, Vector2 point, System.Random random)
    {
        RelocateGroup group = relocateGroups[groupIndex];
        List<Vector2> done = relocatedPositions[groupIndex];

        // 옮기는 중인 오브젝트 자신의 금지 구역(원래 자리 기준)은 무시한다. 그렇지 않으면 원래 자리 근처를 못 쓴다.
        if (IsInExclusionZone(point, group.footprintRadius, relocating)) return false;
        if (!PropScatterPlanner.IsFarFromAll(done, point, group.minDistanceBetween)) return false;
        if (!TryFindGround(point, out RaycastHit ground)) return false;

        float relativeHeight = ground.point.y - transform.position.y;
        if (relativeHeight < heightRange.x || relativeHeight > heightRange.y) return false;
        if (Vector3.Angle(ground.normal, Vector3.up) > group.maxSlopeAngle) return false;
        if (OverlapsNonGround(ground.point, group.footprintRadius)) return false;
        if (group.requireNavMesh && !IsNearNavMesh(ground.point)) return false;
        if (group.reachableFrom != null && !IsReachable(group.reachableFrom.position, ground.point)) return false;

        Transform target = relocationTargets[groupIndex][done.Count];
        float yaw = group.randomYaw ? PropScatterPlanner.Range(random, 0f, 360f) : target.eulerAngles.y;
        pivotHeights.TryGetValue(target, out float pivotHeight);

        target.SetPositionAndRotation(ground.point + Vector3.up * pivotHeight, Quaternion.Euler(0f, yaw, 0f));
        done.Add(point);
        return true;
    }

    private NavMeshPath reachPath;

    /// <summary>from에서 to까지 NavMesh 경로가 끝까지 이어지는지. 플레이어는 CharacterController로 움직이지만
    /// NavMesh가 "걸어서 갈 수 있는 바닥"을 나타내므로 도달 가능성의 근사로 쓴다.</summary>
    private bool IsReachable(Vector3 from, Vector3 to)
    {
        if (!NavMesh.SamplePosition(from, out NavMeshHit a, 3f, NavMesh.AllAreas)) return false;
        if (!NavMesh.SamplePosition(to, out NavMeshHit b, 1.5f, NavMesh.AllAreas)) return false;
        reachPath ??= new NavMeshPath();
        return NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, reachPath)
               && reachPath.status == NavMeshPathStatus.PathComplete;
    }

    private static float MeasurePivotHeight(Transform t)
    {
        MeshRenderer[] renderers = t.GetComponentsInChildren<MeshRenderer>();
        if (renderers.Length == 0) return 0f;
        float minY = float.MaxValue;
        foreach (MeshRenderer r in renderers) minY = Mathf.Min(minY, r.bounds.min.y);
        return t.position.y - minY;
    }

    /// <summary>플레이어가 걸어서 닿을 수 있는 곳인지 대략 확인: 바로 근처에 NavMesh가 있어야 한다.</summary>
    private static bool IsNearNavMesh(Vector3 point)
    {
        if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) return false;
        Vector2 d = new Vector2(hit.position.x - point.x, hit.position.z - point.z);
        return d.sqrMagnitude < 1f;
    }

    public void Clear()
    {
        if (container == null) return;
        // Play 중 Destroy는 프레임 끝까지 미뤄진다. 그 사이 다시 Generate하면 이전 소품의 충돌체가
        // 겹침 검사에 걸려 같은 시드인데 다른 배치가 나온다. 먼저 비활성화해 물리 검사에서 즉시 빼낸다.
        container.gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(container.gameObject);
        else DestroyImmediate(container.gameObject);
        container = null;
        PlacedCount = 0;
    }

    private bool TryPlace(Entry entry, Vector2 point, System.Random random)
    {
        if (IsInExclusionZone(point, entry.footprintRadius)) return false;
        if (!TryFindGround(point, out RaycastHit ground)) return false;

        float relativeHeight = ground.point.y - transform.position.y;
        if (relativeHeight < heightRange.x || relativeHeight > heightRange.y) return false;
        if (Vector3.Angle(ground.normal, Vector3.up) > entry.maxSlopeAngle) return false;
        if (OverlapsNonGround(ground.point, entry.footprintRadius)) return false;

        // 검사를 모두 통과한 뒤에만 난수를 더 쓴다. 실패한 후보가 난수를 소모하지 않아야
        // "같은 시드 → 같은 결과"가 씬 조건이 같을 때 안정적으로 유지된다.
        GameObject prefab = entry.variants[random.Next(entry.variants.Length)];
        float scale = PropScatterPlanner.Range(random, entry.scaleRange.x, entry.scaleRange.y);
        float yaw = PropScatterPlanner.Range(random, 0f, 360f);
        if (prefab == null) return false;

        Quaternion tilt = Quaternion.Slerp(Quaternion.identity,
            Quaternion.FromToRotation(Vector3.up, ground.normal), entry.alignToNormal);
        Vector3 position = ground.point - Vector3.up * entry.sinkDepth;

        GameObject instance = Instantiate(prefab, position, tilt * Quaternion.Euler(0f, yaw, 0f), container);
        instance.transform.localScale = prefab.transform.localScale * scale;
        if (entry.blocksMovement) AddBlocker(instance, entry);
        return true;
    }

    private bool IsInExclusionZone(Vector2 point, float radius, HashSet<Transform> ignore = null)
    {
        if (exclusionZones == null) return false;
        foreach (ExclusionZone zone in exclusionZones)
        {
            if (zone.target == null) continue;
            if (ignore != null && ignore.Contains(zone.target)) continue;
            Vector2 c = new Vector2(zone.target.position.x, zone.target.position.z);
            float r = zone.radius + radius;
            if ((point - c).sqrMagnitude < r * r) return true;
        }
        return false;
    }

    /// <summary>위에서 아래로 쏴서 가장 먼저 맞는 것이 지면일 때만 성공. 상자·벽 위에는 놓지 않는다.</summary>
    private bool TryFindGround(Vector2 point, out RaycastHit ground)
    {
        ground = default;
        Vector3 origin = new Vector3(point.x, transform.position.y + raycastHeight, point.y);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, rayHits, raycastHeight * 2f, ~0, QueryTriggerInteraction.Ignore);
        if (count == 0) return false;

        int nearest = 0;
        for (int i = 1; i < count; i++)
            if (rayHits[i].distance < rayHits[nearest].distance) nearest = i;

        if (!IsGround(rayHits[nearest].collider)) return false;
        ground = rayHits[nearest];
        return true;
    }

    private bool OverlapsNonGround(Vector3 point, float radius)
    {
        Vector3 center = point + Vector3.up * (radius + 0.5f);
        int count = Physics.OverlapSphereNonAlloc(center, radius + colliderClearance, overlapHits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = overlapHits[i];
            if (IsGround(c)) continue;
            if (container != null && c.transform.IsChildOf(container)) continue; // 간격은 Planner가 이미 보장
            return true;
        }
        return false;
    }

    private bool IsGround(Collider collider)
    {
        if (groundRoots == null) return false;
        foreach (Transform root in groundRoots)
            if (root != null && collider.transform.IsChildOf(root)) return true;
        return false;
    }

    private static void AddBlocker(GameObject instance, Entry entry)
    {
        // 프리팹에 이미 충돌체가 있으면(바위의 MeshCollider) 그대로 쓰고, 없으면 줄기 크기의 캡슐을 붙인다.
        if (instance.GetComponentInChildren<Collider>() == null)
        {
            var capsule = instance.AddComponent<CapsuleCollider>();
            capsule.radius = entry.obstacleRadius;
            capsule.height = entry.obstacleHeight;
            capsule.center = new Vector3(0f, entry.obstacleHeight * 0.5f, 0f);
        }

        // 적(NavMeshAgent)이 피해 가도록 NavMesh에 구멍을 낸다. 움직이지 않는 소품이라 정지 상태에서만 깎는다.
        var obstacle = instance.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Capsule;
        obstacle.radius = entry.obstacleRadius;
        obstacle.height = entry.obstacleHeight;
        obstacle.center = new Vector3(0f, entry.obstacleHeight * 0.5f, 0f);
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
    }

    private void OnDrawGizmosSelected()
    {
        // 배치 영역과 금지 구역을 Scene 뷰에 표시한다.
        Gizmos.color = new Color(0.4f, 1f, 0.4f, 0.6f);
        Vector3 c = transform.position + Vector3.up * ((heightRange.x + heightRange.y) * 0.5f);
        Gizmos.DrawWireCube(c, new Vector3(areaSize.x, heightRange.y - heightRange.x, areaSize.y));

        if (exclusionZones == null) return;
        Gizmos.color = new Color(1f, 0.4f, 0.3f, 0.8f);
        foreach (ExclusionZone zone in exclusionZones)
            if (zone.target != null) Gizmos.DrawWireSphere(zone.target.position, zone.radius);
    }
}
