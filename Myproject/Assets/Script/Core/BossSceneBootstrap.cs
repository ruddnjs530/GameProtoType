using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// BossScene에서 바로 Play를 눌렀을 때 필드 씬을 거쳐 보스 씬으로 다시 들어오게 한다.
/// BossScene에는 플레이어·HUD·매니저가 없고(필드 씬에서 KeepForRun으로 넘어온다) 단독으로는 실행되지 않아
/// 보스를 수정할 때마다 필드부터 플레이해야 했다. 매니저를 따로 만들지 않고 실제 포탈과 같은 경로를 타서
/// 플레이어 상태·보스 생성 방식이 실제 플레이와 달라지지 않게 한다.
/// 빌드는 Title부터 시작하므로 이 코드가 동작하지 않는다.
/// </summary>
public static class BossSceneBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapIfNeeded()
    {
        if (SceneManager.GetActiveScene().name != GameManager.BossSceneName) return;
        if (GameManager.Instance != null) return; // 이미 필드에서 넘어온 경우

        Debug.Log("BossScene 단독 실행: 필드 씬을 거쳐 보스 씬으로 다시 들어갑니다.");
        SceneManager.sceneLoaded += OnFieldSceneLoaded;
        SceneManager.LoadScene(GameManager.FieldSceneName);
    }

    private static void OnFieldSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != GameManager.FieldSceneName) return;
        SceneManager.sceneLoaded -= OnFieldSceneLoaded;

        if (GameManager.Instance == null)
        {
            Debug.LogWarning("BossScene 단독 실행 실패: 필드 씬에 GameManager가 없음");
            return;
        }
        GameManager.Instance.TravelToBossSceneWhenReady();
    }
}
