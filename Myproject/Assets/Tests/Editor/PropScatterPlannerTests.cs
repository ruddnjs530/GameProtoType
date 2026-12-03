using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// 게임 스크립트가 Assembly-CSharp에 있어 리플렉션으로 호출한다(EnemyRoamingTests와 같은 방식).
public class PropScatterPlannerTests
{
    private MethodInfo plan;
    private FieldInfo positionField, radiusField, entryField;

    [SetUp]
    public void SetUp()
    {
        Assembly game = Assembly.Load("Assembly-CSharp");
        Type planner = game.GetType("PropScatterPlanner", true);
        Type placement = game.GetType("ScatterPlacement", true);
        plan = planner.GetMethod("Plan", BindingFlags.Public | BindingFlags.Static);
        positionField = placement.GetField("position");
        radiusField = placement.GetField("radius");
        entryField = placement.GetField("entryIndex");
    }

    private struct P { public int entry; public Vector2 pos; public float radius; }

    private List<P> Plan(int seed, int[] counts, float[] radii, Func<int, Vector2, bool> tryPlace = null,
        Vector2? center = null, Vector2? size = null)
    {
        var result = (IList)plan.Invoke(null, new object[]
        {
            center ?? Vector2.zero, size ?? new Vector2(100f, 100f), counts, radii, 30, new System.Random(seed), tryPlace
        });
        var list = new List<P>();
        foreach (object o in result)
            list.Add(new P { entry = (int)entryField.GetValue(o), pos = (Vector2)positionField.GetValue(o), radius = (float)radiusField.GetValue(o) });
        return list;
    }

    [Test]
    public void SameSeed_GivesSamePlacements()
    {
        var a = Plan(42, new[] { 10, 40 }, new[] { 4f, 1f });
        var b = Plan(42, new[] { 10, 40 }, new[] { 4f, 1f });
        Assert.AreEqual(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++)
        {
            Assert.AreEqual(a[i].entry, b[i].entry);
            Assert.AreEqual(a[i].pos, b[i].pos);
        }
    }

    [Test]
    public void DifferentSeed_GivesDifferentPlacements()
    {
        var a = Plan(1, new[] { 20 }, new[] { 2f });
        var b = Plan(2, new[] { 20 }, new[] { 2f });
        Assert.AreNotEqual(a[0].pos, b[0].pos);
    }

    [Test]
    public void Placements_KeepFootprintSpacing_AcrossEntries()
    {
        // 나무(반지름 4)와 덤불(반지름 1)이 섞여도 서로 (r1 + r2)보다 가까우면 안 된다.
        var placed = Plan(7, new[] { 15, 60 }, new[] { 4f, 1f });
        for (int i = 0; i < placed.Count; i++)
            for (int j = i + 1; j < placed.Count; j++)
            {
                float min = placed[i].radius + placed[j].radius;
                Assert.GreaterOrEqual(Vector2.Distance(placed[i].pos, placed[j].pos), min - 0.0001f);
            }
    }

    [Test]
    public void Placements_StayInsideArea_AroundCenter_NotWorldOrigin()
    {
        Vector2 center = new Vector2(500f, -800f);
        Vector2 size = new Vector2(40f, 20f);
        var placed = Plan(3, new[] { 50 }, new[] { 0.5f }, null, center, size);
        Assert.Greater(placed.Count, 0);
        foreach (P p in placed)
        {
            Assert.LessOrEqual(Mathf.Abs(p.pos.x - center.x), size.x * 0.5f);
            Assert.LessOrEqual(Mathf.Abs(p.pos.y - center.y), size.y * 0.5f);
        }
    }

    [Test]
    public void RejectedCandidates_AreNotPlaced()
    {
        // 씬 조건(예: 절벽, 금지 구역)으로 거절된 후보는 결과에 없어야 한다.
        var placed = Plan(5, new[] { 30 }, new[] { 1f }, (entry, p) => p.x > 0f);
        Assert.Greater(placed.Count, 0);
        foreach (P p in placed) Assert.Greater(p.pos.x, 0f);
    }

    [Test]
    public void IsFarFromAll_RejectsPointsCloserThanMinDistance()
    {
        // 아이템 상자처럼 같은 그룹끼리 최소 거리를 두는 판정
        MethodInfo far = Assembly.Load("Assembly-CSharp").GetType("PropScatterPlanner", true)
            .GetMethod("IsFarFromAll", BindingFlags.Public | BindingFlags.Static);
        var points = new List<Vector2> { new Vector2(0f, 0f), new Vector2(30f, 0f) };
        Assert.IsFalse((bool)far.Invoke(null, new object[] { points, new Vector2(10f, 0f), 20f }));
        Assert.IsTrue((bool)far.Invoke(null, new object[] { points, new Vector2(15f, 25f), 20f }));
        Assert.IsTrue((bool)far.Invoke(null, new object[] { new List<Vector2>(), Vector2.zero, 20f }));
    }

    [Test]
    public void EarlierEntriesClaimSpaceFirst()
    {
        // 상자 그룹(앞 항목)이 소품(뒤 항목)보다 먼저 배치돼야 공간이 부족해도 상자가 빠지지 않는다.
        var placed = Plan(11, new[] { 6, 400 }, new[] { 3f, 2f }, null, Vector2.zero, new Vector2(60f, 60f));
        int boxes = 0;
        foreach (P p in placed) if (p.entry == 0) boxes++;
        Assert.AreEqual(6, boxes);
        for (int i = 0; i < 6; i++) Assert.AreEqual(0, placed[i].entry);
    }

    [Test]
    public void NeverPlacesMoreThanRequested_AndStopsWhenFull()
    {
        // 영역 10x10에 반지름 5짜리 100개는 들어갈 수 없다. 무한 루프 없이 가능한 만큼만 놓는다.
        var placed = Plan(9, new[] { 100 }, new[] { 5f }, null, Vector2.zero, new Vector2(10f, 10f));
        Assert.LessOrEqual(placed.Count, 100);
        Assert.Less(placed.Count, 5);
    }
}
