using System.IO;
using UnityEditor;
using UnityEngine;

namespace GameCore.Editor
{
    /// <summary>用编辑器场景资源槽位编辑运行时的场景名列表。</summary>
    [CustomEditor(typeof(CoreSceneController))]
    public sealed class CoreSceneControllerEditor : UnityEditor.Editor
    {
        SerializedProperty _levelSceneNames;

        void OnEnable()
        {
            _levelSceneNames = serializedObject.FindProperty("levelSceneNames");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script", "levelSceneNames");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("静态关卡列表", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "将场景资源拖入对应槽位。保存完整资源路径以避免同名场景冲突；旧场景名仍兼容，加载顺序与此列表一致。",
                MessageType.Info);

            int newSize = EditorGUILayout.IntField(
                new GUIContent("关卡数量", "需要按顺序加载的关卡数量"),
                _levelSceneNames.arraySize);
            _levelSceneNames.arraySize = Mathf.Max(0, newSize);

            EditorGUI.indentLevel++;
            for (int i = 0; i < _levelSceneNames.arraySize; i++)
            {
                SerializedProperty element = _levelSceneNames.GetArrayElementAtIndex(i);
                SceneAsset current = FindSceneAsset(element.stringValue);
                EditorGUI.BeginChangeCheck();
                var selected = (SceneAsset)EditorGUILayout.ObjectField(
                    new GUIContent($"关卡 {i + 1}", "拖入场景资源，自动记录其完整资源路径"),
                    current,
                    typeof(SceneAsset),
                    false);

                if (EditorGUI.EndChangeCheck())
                {
                    element.stringValue = selected == null
                        ? string.Empty
                        : AssetDatabase.GetAssetPath(selected);
                }
            }
            EditorGUI.indentLevel--;

            serializedObject.ApplyModifiedProperties();
        }

        static SceneAsset FindSceneAsset(string sceneNameOrPath)
        {
            if (string.IsNullOrEmpty(sceneNameOrPath)) return null;

            var byPath = AssetDatabase.LoadAssetAtPath<SceneAsset>(sceneNameOrPath);
            if (byPath != null) return byPath;

            foreach (string guid in AssetDatabase.FindAssets($"\"{sceneNameOrPath}\" t:Scene"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == sceneNameOrPath)
                    return AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            }
            return null;
        }
    }
}
