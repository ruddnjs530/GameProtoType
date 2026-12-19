using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

// 터렛 타겟 탐색 Stopwatch 벤치마크. 자료구조를 바꾸기 전후에 같은 조건으로 비교하려고
// 구조와 무관한 진입점(OnTriggerEnter / OnTriggerExit / UpdateTargeting)만 호출한다.
// 결과는 콘솔에 "[TurretBench]"로 시작하는 줄로 남는다. 일반 테스트 실행에서는 돌지 않도록 Explicit로 둔다.
[Explicit, Category("Benchmark")]
public class TurretTargetingBenchmark
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private const float Radius = 5f;            // 드론 터렛 감지 반경(약 5.6m) 안쪽
    private const int Seed = 1234;
    private const int Warmup = 50;
    private const int Iterations = 1000;
    private const int Batches = 20;
    private const int AllocIterations = 100;

    private readonly List<GameObject> objects = new List<GameObject>();
    private Component turret;
    private Action<Collider> enter, exit;
    private Action<float> updateTargeting;
    private FieldInfo attackTargetField;
    private readonly List<Transform> enemyTransforms = new List<Transform>();
    private readonly List<Collider> enemyColliders = new List<Collider>();

    [TearDown]
    public void TearDown()
    {

        for (int i = objects.Count - 1; i >= 0; i--)
            if (objects[i] != null) Object.DestroyImmediate(objects[i]);
        objects.Clear();
        enemyTransforms.Clear();
        enemyColliders.Clear();
    }

    [TestCase(20)]
    [TestCase(50)]
    [TestCase(500)]
    [TestCase(1000)]
    public void Measure(int n)
    {
        Setup(n);
        var sb = new StringBuilder();
        sb.AppendLine($"[TurretBench] N={n} warmup={Warmup} iterations={Iterations} batches={Batches} seed={Seed}");
        MeasureInsertRemove(n, sb);
        MeasureRefresh(n, sb);
        MeasureTargetLost(n, sb, moveAfterRefresh: false);
        MeasureTargetLost(n, sb, moveAfterRefresh: true);
        Debug.Log(sb.ToString());
        TestContext.WriteLine(sb.ToString());
    }

    private void Setup(int n)
    {
        Assembly game = Assembly.Load("Assembly-CSharp");
        Type enemyType = game.GetType("Enemy", true);
        Type turretType = game.GetType("TurretObject", true);
        var turretObject = new GameObject("BenchTurret");
        objects.Add(turretObject);
        turret = turretObject.AddComponent(turretType);
        turretType.GetField("currentRateOfFire", Fields).SetValue(turret, -100f);
        // 리플렉션 Invoke는 호출마다 배열 할당과 박싱이 생겨 측정을 오염시키므로 대리자로 묶는다.
        enter = (Action<Collider>)Delegate.CreateDelegate(typeof(Action<Collider>), turret, turretType.GetMethod("OnTriggerEnter", Fields));
        exit = (Action<Collider>)Delegate.CreateDelegate(typeof(Action<Collider>), turret, turretType.GetMethod("OnTriggerExit", Fields));
        updateTargeting = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), turret, turretType.GetMethod("UpdateTargeting", Fields));
        attackTargetField = turretType.GetField("attackTarget", Fields);
        FieldInfo enemyBody = enemyType.GetField("enemyBody", Fields);

        for (int i = 0; i < n; i++)
        {
            var obj = new GameObject("BenchEnemy" + i);
            objects.Add(obj);
            obj.tag = "Enemy";
            Component enemy = obj.AddComponent(enemyType);
            enemyBody.SetValue(enemy, obj.transform);
            enemyColliders.Add(obj.AddComponent<BoxCollider>());
            enemyTransforms.Add(obj.transform);
        }
    }

    private void Randomize(System.Random random)
    {
        for (int i = 0; i < enemyTransforms.Count; i++)
        {
            double angle = random.NextDouble() * Math.PI * 2;
            double r = Math.Sqrt(random.NextDouble()) * Radius;
            enemyTransforms[i].position = new Vector3((float)(Math.Cos(angle) * r), 0f, (float)(Math.Sin(angle) * r));
        }
    }

    private void Jitter(System.Random random, float amount)
    {
        for (int i = 0; i < enemyTransforms.Count; i++)
        {
            Vector3 p = enemyTransforms[i].position;
            p.x += (float)(random.NextDouble() * 2 - 1) * amount;
            p.z += (float)(random.NextDouble() * 2 - 1) * amount;
            enemyTransforms[i].position = p;
        }
    }

    private Collider lostCollider;
    private void RefreshOnce() => updateTargeting(0.5f);
    private void LoseTarget() { exit(lostCollider); updateTargeting(0f); }

    // Unity Test Framework의 Is.Not.AllocatingGCMemory()와 같은 방식: 현재 스레드의 GC.Alloc 샘플 수(할당 횟수)를 센다.
    // 바이트 수는 알 수 없어 Play 모드 Profiler로 따로 본다.
    private static int CountAllocs(Action action)
    {
        Recorder recorder = Recorder.Get("GC.Alloc");
        recorder.enabled = false;
        recorder.FilterToCurrentThread();
        recorder.enabled = true;
        try { action(); }
        finally
        {
            recorder.enabled = false;
            recorder.CollectFromAllThreads();
        }
        return recorder.sampleBlockCount;
    }

    private void EnterAll() { for (int i = 0; i < enemyColliders.Count; i++) enter(enemyColliders[i]); }
    private void ExitAll() { for (int i = 0; i < enemyColliders.Count; i++) exit(enemyColliders[i]); }

    private static double TicksToMicros(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

    // 삽입·삭제: 한 배치에서 N개를 넣고 무작위 순서로 N개를 빼며, 1회당 평균을 배치마다 기록한다.
    private void MeasureInsertRemove(int n, StringBuilder sb)
    {
        var random = new System.Random(Seed);
        var order = new int[n];
        var insert = new List<double>();
        var remove = new List<double>();
        for (int b = 0; b < Batches + 2; b++)
        {
            Randomize(random);
            for (int i = 0; i < n; i++) order[i] = i;
            for (int i = n - 1; i > 0; i--) { int j = random.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }

            long t0 = Stopwatch.GetTimestamp();
            for (int i = 0; i < n; i++) enter(enemyColliders[i]);
            long t1 = Stopwatch.GetTimestamp();
            for (int i = 0; i < n; i++) exit(enemyColliders[order[i]]);
            long t2 = Stopwatch.GetTimestamp();

            if (b < 2) continue; // 워밍업
            insert.Add(TicksToMicros(t1 - t0) / n);
            remove.Add(TicksToMicros(t2 - t1) / n);
        }
        // 할당은 시간 측정과 따로 한 배치를 더 돌려 센다(기록기가 시간에 끼어들지 않도록).
        Randomize(random);
        int insertAllocs = CountAllocs(EnterAll);
        int removeAllocs = CountAllocs(ExitAll);
        sb.AppendLine(Format("Insert(1회)", insert, (double)insertAllocs / n));
        sb.AppendLine(Format("Remove(1회)", remove, (double)removeAllocs / n));
    }

    // 0.5초 갱신 + 타겟 선정: 매 회 모든 적을 무작위로 다시 배치한 뒤(측정 제외) UpdateTargeting(0.5)을 잰다.
    private void MeasureRefresh(int n, StringBuilder sb)
    {
        var random = new System.Random(Seed + 1);
        EnterAll();
        var samples = new List<double>(Iterations);
        for (int i = 0; i < Warmup; i++) { Randomize(random); updateTargeting(0.5f); }

        int correct = 0;
        for (int i = 0; i < Iterations; i++)
        {
            Randomize(random);
            long t0 = Stopwatch.GetTimestamp();
            updateTargeting(0.5f);
            long t1 = Stopwatch.GetTimestamp();
            samples.Add(TicksToMicros(t1 - t0));
            if (ReferenceEquals(attackTargetField.GetValue(turret), Nearest(-1))) correct++;
        }
        int allocs = 0;
        for (int i = 0; i < AllocIterations; i++) { Randomize(random); allocs += CountAllocs(RefreshOnce); }
        sb.AppendLine(Format("Refresh+Select", samples, (double)allocs / AllocIterations) +
                      $" exactNearest={correct}/{Iterations}");
        ExitAll();
    }

    // 타겟 상실 → 대체 타겟 선정: 현재 타겟을 이탈시키고 같은 프레임의 UpdateTargeting(0)을 잰다.
    // moveAfterRefresh=true면 갱신 뒤 적이 조금씩 움직인 상황(갱신 주기 사이)을 흉내 낸다.
    private void MeasureTargetLost(int n, StringBuilder sb, bool moveAfterRefresh)
    {
        var random = new System.Random(Seed + 2);
        EnterAll();
        var samples = new List<double>(Iterations);
        int correct = 0, measured = 0, allocs = 0;
        for (int i = 0; i < Warmup + Iterations + AllocIterations; i++)
        {
            Randomize(random);
            updateTargeting(0.5f);
            if (moveAfterRefresh) Jitter(random, 1f);
            var target = attackTargetField.GetValue(turret) as GameObject;
            if (target == null) continue;
            int lostIndex = enemyTransforms.IndexOf(target.transform);
            Collider lost = enemyColliders[lostIndex];

            if (i >= Warmup + Iterations)
            {
                lostCollider = lost;
                allocs += CountAllocs(LoseTarget);
                enter(lost);
                continue;
            }
            long t0 = Stopwatch.GetTimestamp();
            exit(lost);
            updateTargeting(0f);
            long t1 = Stopwatch.GetTimestamp();

            if (i >= Warmup)
            {
                samples.Add(TicksToMicros(t1 - t0));
                measured++;
                if (ReferenceEquals(attackTargetField.GetValue(turret), Nearest(lostIndex))) correct++;
            }
            enter(lost);
        }
        string label = moveAfterRefresh ? "TargetLost(이동 후)" : "TargetLost(정지)";
        sb.AppendLine(Format(label, samples, (double)allocs / AllocIterations) + $" exactNearest={correct}/{measured}");
        ExitAll();
    }

    private GameObject Nearest(int excluded)
    {
        GameObject best = null;
        float bestDistance = float.PositiveInfinity;
        Vector3 origin = turret.transform.position;
        for (int i = 0; i < enemyTransforms.Count; i++)
        {
            if (i == excluded) continue;
            float d = (enemyTransforms[i].position - origin).sqrMagnitude;
            if (d < bestDistance) { bestDistance = d; best = enemyTransforms[i].gameObject; }
        }
        return best;
    }

    private static string Format(string label, List<double> samples, double? gcPerCall)
    {
        var sorted = new List<double>(samples);
        sorted.Sort();
        double sum = 0;
        foreach (double s in sorted) sum += s;
        double mean = sum / sorted.Count;
        double median = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2]
            : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        double p95 = sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * 0.95) - 1)];
        string gc = gcPerCall.HasValue ? $" GC.Alloc={gcPerCall.Value:F2}회/호출" : "";
        return $"  {label}: mean={mean:F3}µs median={median:F3}µs p95={p95:F3}µs min={sorted[0]:F3}µs (n={sorted.Count}){gc}";
    }
}
