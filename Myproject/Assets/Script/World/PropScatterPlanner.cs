using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>배치가 확정된 소품 하나. 위치는 XZ 평면 좌표, radius는 다른 소품과 띄울 반지름.</summary>
public struct ScatterPlacement
{
    public int entryIndex;
    public Vector2 position;
    public float radius;

    public ScatterPlacement(int entryIndex, Vector2 position, float radius)
    {
        this.entryIndex = entryIndex;
        this.position = position;
        this.radius = radius;
    }
}

/// <summary>
/// 소품 랜덤 배치의 "어디에 놓을지" 계산만 담당하는 순수 로직.
/// 물리·씬에 의존하지 않아 EditMode 테스트로 검증한다(PropScatterPlannerTests).
///
/// 왜 분리했나:
///   랜덤 맵(Phase 6)에서는 모듈마다 같은 규칙으로 배치해야 하고, 멀티플레이에서는 두 클라이언트가
///   같은 시드로 같은 결과를 얻어야 한다. "같은 시드 → 같은 배치"를 테스트로 보장하려면
///   레이캐스트 같은 씬 의존 부분과 분리돼 있어야 한다.
///
/// 방식(다트 던지기 방식의 포아송 디스크 근사):
///   영역 안에서 무작위 점을 뽑고, 이미 놓인 소품과 (내 반지름 + 상대 반지름)보다 가까우면 버린다.
///   그래서 소품이 서로 겹치거나 한곳에 뭉치지 않고 고르게 퍼진다.
/// </summary>
public static class PropScatterPlanner
{
    /// <summary>center를 중심으로 size 크기의 사각형 안에서 점을 고르게 고른다.</summary>
    public static Vector2 RandomPointInArea(Vector2 center, Vector2 size, System.Random random)
    {
        float x = (float)(random.NextDouble() - 0.5) * size.x;
        float y = (float)(random.NextDouble() - 0.5) * size.y;
        return center + new Vector2(x, y);
    }

    /// <summary>min~max 사이 실수. UnityEngine.Random 대신 주입한 System.Random을 써서 시드를 고정할 수 있게 한다.</summary>
    public static float Range(System.Random random, float min, float max)
    {
        return min + (float)random.NextDouble() * (max - min);
    }

    /// <summary>p에 반지름 radius인 소품을 놓아도 기존 소품과 겹치지 않는지.</summary>
    public static bool HasClearance(IReadOnlyList<ScatterPlacement> placed, Vector2 p, float radius)
    {
        // 수백 개 규모라 전수 검사로 충분하다. 수천 개로 늘면 격자(공간 해시)로 바꿀 것.
        for (int i = 0; i < placed.Count; i++)
        {
            float minDistance = radius + placed[i].radius;
            if ((placed[i].position - p).sqrMagnitude < minDistance * minDistance) return false;
        }
        return true;
    }

    /// <summary>p가 기존 점들과 모두 minDistance 이상 떨어져 있는지. 같은 종류(아이템 상자 등)를 맵 전체에 흩어 놓을 때 쓴다.</summary>
    public static bool IsFarFromAll(IReadOnlyList<Vector2> points, Vector2 p, float minDistance)
    {
        float min2 = minDistance * minDistance;
        for (int i = 0; i < points.Count; i++)
            if ((points[i] - p).sqrMagnitude < min2) return false;
        return true;
    }

    /// <summary>
    /// 항목 순서대로 counts[i]개씩 배치를 시도한다. 큰 소품(나무)을 앞에 두면 큰 것부터 자리를 잡는다.
    /// tryPlace는 호출자가 씬 조건(지면·경사·금지 구역 등)을 검사하고 실제로 놓았으면 true를 돌려준다.
    /// tryPlace 안에서도 같은 random을 써야(회전·크기 등) 시드 하나로 전체 결과가 고정된다.
    /// </summary>
    public static List<ScatterPlacement> Plan(
        Vector2 center, Vector2 size,
        int[] counts, float[] radii,
        int attemptsPerItem,
        System.Random random,
        Func<int, Vector2, bool> tryPlace)
    {
        if (counts == null || radii == null) throw new ArgumentNullException(counts == null ? nameof(counts) : nameof(radii));
        if (counts.Length != radii.Length) throw new ArgumentException("counts와 radii의 길이가 같아야 한다.");

        var placed = new List<ScatterPlacement>();
        for (int entry = 0; entry < counts.Length; entry++)
        {
            for (int n = 0; n < counts[entry]; n++)
            {
                for (int attempt = 0; attempt < attemptsPerItem; attempt++)
                {
                    Vector2 p = RandomPointInArea(center, size, random);
                    if (!HasClearance(placed, p, radii[entry])) continue;
                    if (tryPlace != null && !tryPlace(entry, p)) continue;

                    placed.Add(new ScatterPlacement(entry, p, radii[entry]));
                    break;
                }
                // 시도 횟수를 다 쓰면 그 소품은 건너뛴다. 공간이 부족해도 무한 루프에 빠지지 않게 하기 위함.
            }
        }
        return placed;
    }
}
