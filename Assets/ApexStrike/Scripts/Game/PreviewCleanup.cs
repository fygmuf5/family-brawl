using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 移除編輯模式預覽物件 (名稱以「【預覽】」開頭，含舊版「【預覽】APEX STRIKE」)。
    /// 預覽物件是 DontSave 的暫存物件；若沒清掉被帶進 Play，材質失效會變成洋紅色破圖。
    /// </summary>
    public static class PreviewCleanup
    {
        public const string Prefix = "【預覽】";

        public static void RemoveAll()
        {
#if UNITY_EDITOR
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go == null || go.transform.parent != null) continue;
                if (!go.name.StartsWith(Prefix)) continue;
                if (UnityEditor.EditorUtility.IsPersistent(go)) continue;   // 專案中的資產 (Prefab) 不動
                Object.DestroyImmediate(go);
            }
#endif
        }
    }
}
