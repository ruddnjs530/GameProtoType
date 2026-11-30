using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// 게임 스크립트가 Assembly-CSharp에 있어 테스트 어셈블리에서 직접 참조할 수 없으므로 리플렉션으로 호출한다(TurretTargetingTests와 같은 방식).
public class EnemySensesTests
{
    private const float ViewDistance = 15f;
    private const float ViewAngle = 140f;
    private const float NearRadius = 5f;

    private MethodInfo canDetect;
    private MethodInfo shouldKeep;
    private MethodInfo shouldKeepWithAggro;
    private MethodInfo inAttackRange;

    [SetUp]
    public void SetUp()
    {
        Type senses = Assembly.Load("Assembly-CSharp").GetType("EnemySenses", true);
        canDetect = senses.GetMethod("CanDetect", BindingFlags.Public | BindingFlags.Static);
        shouldKeep = senses.GetMethod("ShouldKeepTarget", new[] { typeof(Vector3), typeof(Vector3), typeof(float) });
        shouldKeepWithAggro = senses.GetMethod("ShouldKeepTarget", new[] { typeof(Vector3), typeof(Vector3), typeof(float), typeof(float), typeof(float) });
        inAttackRange = senses.GetMethod("IsInAttackRange", BindingFlags.Public | BindingFlags.Static);
    }

    private bool Detect(Vector3 target)
    {
        return (bool)canDetect.Invoke(null, new object[] { Vector3.zero, Vector3.forward, target, ViewDistance, ViewAngle, NearRadius });
    }

    [Test]
    public void InFrontWithinViewDistance_IsDetected()
    {
        Assert.IsTrue(Detect(new Vector3(0, 0, 14)));
        Assert.IsTrue(Detect(new Vector3(8, 0, 10))); // 약 39°
    }

    [Test]
    public void InFrontBeyondViewDistance_IsNotDetected()
    {
        Assert.IsFalse(Detect(new Vector3(0, 0, 16)));
    }

    [Test]
    public void BehindBeyondNearRadius_IsNotDetected()
    {
        Assert.IsFalse(Detect(new Vector3(0, 0, -8)));
    }

    [Test]
    public void BehindWithinNearRadius_IsDetected()
    {
        Assert.IsTrue(Detect(new Vector3(0, 0, -4)));
    }

    [Test]
    public void OutsideViewAngle_IsNotDetected()
    {
        // 시야각 140°(좌우 70°) 밖인 약 80° 방향, 근접 거리 밖
        Assert.IsFalse(Detect(new Vector3(9.8f, 0, 1.7f)));
    }

    [Test]
    public void HeightDifference_IsIgnored()
    {
        // 비행 적처럼 높이 차이가 있어도 수평 거리로 판정한다
        Assert.IsTrue(Detect(new Vector3(0, 10, 14)));
        Assert.IsTrue(Detect(new Vector3(0, -6, -4)));
    }

    [Test]
    public void KeepTarget_UntilLoseDistance()
    {
        Assert.IsTrue((bool)shouldKeep.Invoke(null, new object[] { Vector3.zero, new Vector3(0, 0, 19), 20f }));
        Assert.IsFalse((bool)shouldKeep.Invoke(null, new object[] { Vector3.zero, new Vector3(0, 0, 21), 20f }));
    }

    [Test]
    public void KeepTarget_BeyondLoseDistance_WhileAggro()
    {
        Vector3 far = new Vector3(0, 0, 30);
        // 피격 직후(now < aggroUntil)에는 놓치는 거리 밖이어도 유지
        Assert.IsTrue((bool)shouldKeepWithAggro.Invoke(null, new object[] { Vector3.zero, far, 20f, 10f, 15f }));
        // 시간이 지나면 거리 기준으로 놓침
        Assert.IsFalse((bool)shouldKeepWithAggro.Invoke(null, new object[] { Vector3.zero, far, 20f, 16f, 15f }));
        // 가까우면 시간과 관계없이 유지
        Assert.IsTrue((bool)shouldKeepWithAggro.Invoke(null, new object[] { Vector3.zero, new Vector3(0, 0, 10), 20f, 16f, 15f }));
    }

    [Test]
    public void AttackRange_UsesMarginOnlyWhileAttacking()
    {
        Vector3 target = new Vector3(0, 0, 4.8f);
        Assert.IsFalse((bool)inAttackRange.Invoke(null, new object[] { Vector3.zero, target, 4.5f, false, 0.5f }));
        Assert.IsTrue((bool)inAttackRange.Invoke(null, new object[] { Vector3.zero, target, 4.5f, true, 0.5f }));
        Assert.IsFalse((bool)inAttackRange.Invoke(null, new object[] { Vector3.zero, new Vector3(0, 0, 5.1f), 4.5f, true, 0.5f }));
    }
}
