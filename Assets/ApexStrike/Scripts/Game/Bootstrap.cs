using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 自動啟動：進入 Play 時若場景中沒有 GameDirector，就自動建立。
    /// 因此不需手動設定場景，直接開 SampleScene 按 Play 即可。
    /// (若不想自動啟動，在場景放一個名為 "NoApexStrike" 的物件即可停用。)
    /// </summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (Object.FindAnyObjectByType<GameDirector>() != null) return;
            if (GameObject.Find("NoApexStrike") != null) return;
            new GameObject("APEX STRIKE").AddComponent<GameDirector>();
        }
    }
}
