using UnityEditor;
using UnityEngine;

/// <summary>
/// Standard ↔ Custom/Stylized/Lit 셰이더를 바꿔 끼우는 에디터 메뉴.
///
/// 왜 필요한가: 새 에셋을 추가할 때마다 셰이더를 손으로 고르면 실수(Metallic/Specular 혼동, 렌더 큐 초기화)가 생긴다.
/// Stylized 셰이더는 Standard와 속성 이름·키워드가 같아서 셰이더만 바꿔도 텍스처와 값이 유지되므로,
/// 이 도구는 "어느 셰이더로 바꿀지"와 "렌더 큐 보존"만 책임진다.
///
/// 사용법: Project 창에서 머티리얼(여러 개 가능)을 선택 → 상단 메뉴 Tools > Stylized.
/// </summary>
public static class StylizedMaterialConverter
{
    private const string StandardName = "Standard";
    private const string StandardSpecularName = "Standard (Specular setup)";
    private const string StylizedName = "Custom/Stylized/Lit";
    private const string StylizedSpecularName = "Custom/Stylized/Lit (Specular)";

    [MenuItem("Tools/Stylized/선택한 머티리얼을 Stylized로 변환")]
    private static void ConvertSelectionToStylized()
    {
        int count = 0;
        foreach (Material m in Selection.GetFiltered<Material>(SelectionMode.Assets))
            if (ToStylized(m)) count++;
        Debug.Log($"[Stylized] {count}개 머티리얼을 Stylized로 변환");
    }

    [MenuItem("Tools/Stylized/선택한 머티리얼을 Standard로 되돌리기")]
    private static void RevertSelectionToStandard()
    {
        int count = 0;
        foreach (Material m in Selection.GetFiltered<Material>(SelectionMode.Assets))
            if (ToStandard(m)) count++;
        Debug.Log($"[Stylized] {count}개 머티리얼을 Standard로 되돌림");
    }

    /// <summary>Standard 계열이면 대응하는 Stylized 셰이더로 바꾼다. 이미 Stylized거나 다른 셰이더면 false.</summary>
    public static bool ToStylized(Material material)
    {
        string target = material.shader.name switch
        {
            StandardName => StylizedName,
            StandardSpecularName => StylizedSpecularName,
            _ => null
        };
        return target != null && Swap(material, target);
    }

    /// <summary>Stylized 셰이더면 원래 Standard 계열로 되돌린다. 채도·림 값은 머티리얼에 남지만 Standard는 읽지 않는다.</summary>
    public static bool ToStandard(Material material)
    {
        string target = material.shader.name switch
        {
            StylizedName => StandardName,
            StylizedSpecularName => StandardSpecularName,
            _ => null
        };
        return target != null && Swap(material, target);
    }

    private static bool Swap(Material material, string shaderName)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null)
        {
            Debug.LogError($"[Stylized] 셰이더를 찾을 수 없음: {shaderName}");
            return false;
        }

        Undo.RecordObject(material, "Swap Stylized Shader");
        // 셰이더를 바꾸면 렌더 큐가 셰이더 기본값으로 초기화될 수 있다.
        // 신전 머티리얼처럼 Cutout(2450)인 것이 Opaque(2000)로 바뀌지 않도록 보존한다.
        int queue = material.renderQueue;
        material.shader = shader;
        material.renderQueue = queue;
        EditorUtility.SetDirty(material);
        return true;
    }
}
