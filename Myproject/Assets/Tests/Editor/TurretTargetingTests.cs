using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

// Reflection lets an isolated test assembly exercise the existing Assembly-CSharp
// without moving the game's scripts into a new assembly.
public class TurretTargetingTests
{
    private readonly List<GameObject> objects = new List<GameObject>();
    private Component turret;
    private Type enemyType;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [SetUp]
    public void SetUp()
    {
        Assembly game = Assembly.Load("Assembly-CSharp");
        enemyType = game.GetType("Enemy", true);
        turret = CreateObject("Turret").AddComponent(game.GetType("TurretObject", true));
        Set(turret, "currentRateOfFire", -100f);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = objects.Count - 1; i >= 0; i--)
            if (objects[i] != null) Object.DestroyImmediate(objects[i]);
        objects.Clear();
    }

    private GameObject CreateObject(string name)
    {
        var obj = new GameObject(name);
        objects.Add(obj);
        return obj;
    }

    private Component CreateEnemy(float x)
    {
        GameObject obj = CreateObject("Enemy");
        obj.tag = "Enemy";
        obj.transform.position = new Vector3(x, 0, 0);
        Component enemy = obj.AddComponent(enemyType);
        Set(enemy, "enemyBody", obj.transform);
        obj.AddComponent<BoxCollider>();
        Enter(enemy.GetComponent<Collider>());
        return enemy;
    }

    private static void Set(Component component, string field, object value) =>
        component.GetType().GetField(field, Fields).SetValue(component, value);
    private object Get(string field) => turret.GetType().GetField(field, Fields).GetValue(turret);
    private void Call(string method, params object[] args) =>
        turret.GetType().GetMethod(method, Fields).Invoke(turret, args);
    private void Enter(Collider collider) => Call("OnTriggerEnter", collider);
    private System.Collections.IDictionary Candidates => (System.Collections.IDictionary)Get("detectedColliders");
    private int Count => Candidates.Count;
    // 갱신 주기가 지난 것처럼 UpdateTargeting을 불러 후보 정리와 최근접 선정을 한 번 돌린다.
    private void Refresh() => Call("UpdateTargeting", 0.5f);

    // 후보마다 트리거 안의 콜라이더가 하나 이상 남아 있어야 한다(비면 후보에서 빠져야 함).
    private void AssertCandidates()
    {
        // foreach는 제네릭 Dictionary의 KeyValuePair를 내놓으므로 IDictionaryEnumerator로 직접 순회한다.
        System.Collections.IDictionaryEnumerator entry = Candidates.GetEnumerator();
        while (entry.MoveNext())
        {
            Assert.IsNotNull(entry.Key);
            Assert.Greater(((ICollection<Collider>)entry.Value).Count, 0);
        }
    }

    // 브루트포스로 구한 가장 가까운 적과 터렛의 현재 타겟이 같은지 본다.
    private void AssertTargetIsNearest(IEnumerable<Component> enemies)
    {
        Component expected = null;
        float nearest = float.PositiveInfinity;
        foreach (Component enemy in enemies)
        {
            float distance = (enemy.transform.position - turret.transform.position).sqrMagnitude;
            if (distance < nearest) { nearest = distance; expected = enemy; }
        }
        Assert.AreEqual(expected == null ? null : expected.gameObject, Get("attackTarget"));
    }

    [Test]
    public void AttackKeepsTargetUntilRefreshThenSwitchesWithoutDequeuing()
    {
        Component first = CreateEnemy(5);
        Call("UpdateTargeting", 0f);
        Component closer = CreateEnemy(2);
        Call("UpdateTargeting", 0.49f);
        Assert.AreEqual(first.gameObject, Get("attackTarget"));
        Call("UpdateTargeting", 0.02f);
        Assert.AreEqual(2, Count);
        Assert.AreEqual(closer.gameObject, Get("attackTarget"));
    }

    [Test]
    public void SwitchingTargetsPreservesAccumulatedCooldown()
    {
        CreateEnemy(5);
        Call("Update");
        Set(turret, "currentRateOfFire", 0.25f);
        Component closer = CreateEnemy(2);
        Set(turret, "priorityRefreshElapsed", 0.5f);
        Call("Update");
        Assert.AreEqual(closer.gameObject, Get("attackTarget"));
        Assert.AreEqual(0.25f + Time.deltaTime, (float)Get("currentRateOfFire"), 0.00001f);
    }

    [Test]
    public void MovementOnlyChangesTargetAtRefreshInterval()
    {
        Component first = CreateEnemy(1);
        Component next = CreateEnemy(3);
        Call("UpdateTargeting", 0f);
        first.transform.position = new Vector3(10, 0, 0);
        Call("UpdateTargeting", 0.49f);
        Assert.AreEqual(first.gameObject, Get("attackTarget"));
        Call("UpdateTargeting", 0.02f);
        Assert.AreEqual(next.gameObject, Get("attackTarget"));
        AssertCandidates();
    }

    [Test]
    public void TargetExitSelectsReplacementBeforeRefresh()
    {
        Component first = CreateEnemy(1);
        Component next = CreateEnemy(2);
        Call("UpdateTargeting", 0f);
        Call("OnTriggerExit", first.GetComponent<Collider>());
        Call("UpdateTargeting", 0f);
        Assert.AreEqual(next.gameObject, Get("attackTarget"));
        AssertCandidates();
    }

    [Test]
    public void DisabledTargetIsReplacedWithoutWaitingForRefresh()
    {
        Component first = CreateEnemy(1);
        Component next = CreateEnemy(2);
        Call("UpdateTargeting", 0f);
        ((Behaviour)first).enabled = false;
        Call("UpdateTargeting", 0f);
        Assert.AreEqual(next.gameObject, Get("attackTarget"));
        Assert.AreEqual(1, Count);
        AssertCandidates();
    }

    [Test]
    public void DestroyedTargetIsRemovedAndReplacedInSameUpdate()
    {
        Component first = CreateEnemy(1);
        Component next = CreateEnemy(2);
        Call("UpdateTargeting", 0f);
        Object.DestroyImmediate(first.gameObject);
        Call("UpdateTargeting", 0f);
        Assert.AreEqual(next.gameObject, Get("attackTarget"));
        Assert.AreEqual(1, Count);
        AssertCandidates();
    }

    // 갱신 주기 사이에 타겟을 잃으면 이전 갱신 때의 순서가 아니라 지금 위치 기준으로 가장 가까운 후보를 고른다.
    [Test]
    public void LostTargetBetweenRefreshesSelectsCurrentNearest()
    {
        Component first = CreateEnemy(1);
        CreateEnemy(3);
        Component third = CreateEnemy(5);
        Refresh();
        Assert.AreEqual(first.gameObject, Get("attackTarget"));
        third.transform.position = new Vector3(0.5f, 0, 0); // 갱신 뒤 가장 먼 적이 가장 가까워짐
        Call("OnTriggerExit", first.GetComponent<Collider>());
        Call("UpdateTargeting", 0.1f);
        Assert.AreEqual(third.gameObject, Get("attackTarget"));
        Assert.AreEqual(2, Count);
    }

    [Test]
    public void ArbitraryRemovalsKeepRemainingCandidates()
    {
        var enemies = new List<Component>();
        foreach (float distance in new float[] { 1, 10, 2, 11, 12, 3, 4 })
            enemies.Add(CreateEnemy(distance));
        Call("OnTriggerExit", enemies[3].GetComponent<Collider>());
        AssertCandidates();
        Call("OnTriggerExit", enemies[0].GetComponent<Collider>()); // 가장 가까운 적
        AssertCandidates();
        Call("OnTriggerExit", enemies[0].GetComponent<Collider>()); // Repeated removal is harmless.
        Assert.AreEqual(5, Count);
        AssertCandidates();
        Refresh();
        Assert.AreEqual(enemies[2].gameObject, Get("attackTarget"));
    }

    [Test]
    public void RandomInsertionsAndRemovalsAlwaysSelectNearest()
    {
        var enemies = new List<Component>();
        var random = new System.Random(17);
        for (int i = 0; i < 80; i++) enemies.Add(CreateEnemy((float)random.NextDouble() * 100 + 1));
        Assert.AreEqual(80, Count);
        AssertCandidates();
        while (enemies.Count > 0)
        {
            int index = random.Next(enemies.Count);
            Component enemy = enemies[index];
            Call("OnTriggerExit", enemy.GetComponent<Collider>());
            enemies.RemoveAt(index);
            Assert.AreEqual(enemies.Count, Count);
            AssertCandidates();
            Refresh();
            AssertTargetIsNearest(enemies);
        }
    }

    [Test]
    public void MovingEnemiesAndTurretChangeNearestAtRefresh()
    {
        Component a = CreateEnemy(1);
        Component b = CreateEnemy(2);
        Component c = CreateEnemy(3);
        a.transform.position = new Vector3(9, 0, 0);
        c.transform.position = new Vector3(0.5f, 0, 0);
        Refresh();
        Assert.AreEqual(c.gameObject, Get("attackTarget"));
        turret.transform.position = new Vector3(8, 0, 0);
        Refresh();
        Assert.AreEqual(a.gameObject, Get("attackTarget"));
        b.transform.position = turret.transform.position;
        Refresh();
        Assert.AreEqual(b.gameObject, Get("attackTarget"));
        AssertCandidates();
    }

    [Test]
    public void DuplicateCollidersAndDefaultEnemyIdsDoNotLoseCandidates()
    {
        Component a = CreateEnemy(1);
        CreateEnemy(2); // Both EnemyID values are zero.
        Collider first = a.GetComponent<Collider>();
        Enter(first);
        GameObject child = CreateObject("Child collider");
        child.transform.SetParent(a.transform);
        Collider second = child.AddComponent<BoxCollider>();
        Enter(second);
        Assert.AreEqual(2, Count);
        Call("OnTriggerExit", first);
        Assert.AreEqual(2, Count);
        Call("OnTriggerExit", second);
        Assert.AreEqual(1, Count);
    }

    [Test]
    public void ExitRemovesLastAndOnlyCandidateAndClearsTarget()
    {
        Component near = CreateEnemy(1);
        Component far = CreateEnemy(2);
        Call("OnTriggerExit", far.GetComponent<Collider>());
        Assert.AreEqual(1, Count);
        Call("Update");
        Call("OnTriggerExit", near.GetComponent<Collider>());
        Call("Update");
        Assert.AreEqual(0, Count);
        Assert.IsNull(Get("attackTarget"));
        Assert.AreEqual("Idle", Get("turretState").ToString());
    }

    [Test]
    public void LethalHealthAndDestroyedRootPreserveOtherCandidates()
    {
        Component dead = CreateEnemy(1);
        Component destroyed = CreateEnemy(2);
        Component survivor = CreateEnemy(3);
        Set(dead, "currentHP", 0f);
        Object.DestroyImmediate(destroyed.gameObject);
        Refresh();
        Assert.AreEqual(1, Count);
        Assert.AreEqual(survivor.gameObject, Get("attackTarget"));
        AssertCandidates();
        Enter(dead.GetComponent<Collider>());
        Assert.AreEqual(1, Count);
    }

    [Test]
    public void DeathEventImmediatelyRemovesCandidateAndUnsubscribes()
    {
        Component enemy = CreateEnemy(1);
        var field = enemyType.GetField("OnEnemyDied", Fields);
        ((Delegate)field.GetValue(enemy)).DynamicInvoke(enemy);
        Assert.AreEqual(0, Count);
        Assert.IsNull(field.GetValue(enemy));
    }

    [Test]
    public void DisabledColliderIsPrunedAndStayCanRestoreIt()
    {
        Component enemy = CreateEnemy(1);
        Collider collider = enemy.GetComponent<Collider>();
        collider.enabled = false;
        Call("RefreshCandidates");
        Assert.AreEqual(0, Count);
        collider.enabled = true;
        Call("OnTriggerStay", collider);
        Assert.AreEqual(1, Count);
        ((Behaviour)turret).enabled = false;
        // EditMode does not run ordinary MonoBehaviour lifecycle callbacks.
        Call("OnDisable");
        Assert.AreEqual(0, Count);
        Assert.IsNull(enemyType.GetField("OnEnemyDied", Fields).GetValue(enemy));
        Assert.IsNull(Get("attackTarget"));
    }

    // 보스는 Enemy가 아니고 태그도 "BossEnemy"라 예전에는 후보가 되지 못했다. 공통 기반(CombatTarget)으로 받는지 확인한다.
    [Test]
    public void BossIsRegisteredAndTargetedLikeOtherEnemies()
    {
        Type bossType = Assembly.Load("Assembly-CSharp").GetType("BossEnemy", true);
        GameObject obj = CreateObject("Boss");
        obj.tag = "BossEnemy";
        obj.transform.position = new Vector3(1, 0, 0);
        Component boss = obj.AddComponent(bossType);
        obj.AddComponent<BoxCollider>();
        Component far = CreateEnemy(5);

        Enter(obj.GetComponent<Collider>());
        Assert.AreEqual(2, Count);
        Assert.IsTrue(Candidates.Contains(boss));
        Call("Update");
        Assert.AreEqual(obj, Get("attackTarget"));

        Call("OnTriggerExit", obj.GetComponent<Collider>());
        Assert.AreEqual(1, Count);
        Call("UpdateTargeting", 0f);
        Assert.AreEqual(far.gameObject, Get("attackTarget"));
    }

    [Test]
    public void RepeatedMovementAgreesWithBruteForceNearest()
    {
        var enemies = new List<Component>();
        var random = new System.Random(42);
        for (int i = 0; i < 75; i++) enemies.Add(CreateEnemy(i + 1));
        for (int round = 0; round < 20; round++)
        {
            foreach (Component enemy in enemies)
                enemy.transform.position = new Vector3((float)random.NextDouble() * 100, 0, 0);
            Refresh();
            Assert.AreEqual(75, Count);
            AssertTargetIsNearest(enemies);
            AssertCandidates();
        }
    }
}
