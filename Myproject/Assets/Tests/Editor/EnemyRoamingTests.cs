using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// 게임 스크립트가 Assembly-CSharp에 있어 리플렉션으로 호출한다(EnemySensesTests와 같은 방식).
public class EnemyRoamingTests
{
    private MethodInfo pick;

    [SetUp]
    public void SetUp()
    {
        Type roaming = Assembly.Load("Assembly-CSharp").GetType("EnemyRoaming", true);
        pick = roaming.GetMethod("PickPointInRadius", BindingFlags.Public | BindingFlags.Static);
    }

    private Vector3 Pick(Vector3 center, float radius, System.Random random)
    {
        return (Vector3)pick.Invoke(null, new object[] { center, radius, random });
    }

    [Test]
    public void PointsStayWithinRadiusAroundSpawn_NotWorldOrigin()
    {
        // 원점에서 먼 스폰 지점. 예전 방식(원점 기준)이면 대부분 범위를 벗어난다.
        Vector3 spawn = new Vector3(500f, 3f, -800f);
        var random = new System.Random(1);
        for (int i = 0; i < 500; i++)
        {
            Vector3 p = Pick(spawn, 20f, random);
            Vector2 offset = new Vector2(p.x - spawn.x, p.z - spawn.z);
            Assert.LessOrEqual(offset.magnitude, 20f + 0.001f);
            Assert.AreEqual(spawn.y, p.y);
        }
    }

    [Test]
    public void SameSeed_GivesSamePoints()
    {
        var a = new System.Random(1234);
        var b = new System.Random(1234);
        for (int i = 0; i < 20; i++)
            Assert.AreEqual(Pick(Vector3.zero, 50f, a), Pick(Vector3.zero, 50f, b));
    }

    [Test]
    public void ZeroRadius_ReturnsCenter()
    {
        Vector3 spawn = new Vector3(1f, 2f, 3f);
        Assert.AreEqual(spawn, Pick(spawn, 0f, new System.Random(0)));
    }

    [Test]
    public void PointsSpreadOverWholeDisk_NotOnlyNearCenter()
    {
        // 반지름을 균등하게 뽑으면 중심에 몰린다. 바깥 절반 고리(면적 75%)에 대략 그만큼 떨어지는지 본다.
        var random = new System.Random(7);
        int outer = 0;
        const int count = 2000;
        for (int i = 0; i < count; i++)
        {
            Vector3 p = Pick(Vector3.zero, 10f, random);
            if (new Vector2(p.x, p.z).magnitude > 5f) outer++;
        }
        Assert.That(outer / (float)count, Is.InRange(0.70f, 0.80f));
    }
}
