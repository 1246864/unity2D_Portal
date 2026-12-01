using UnityEditor;
using UnityEngine;

namespace GameCore.Editor
{
    /// <summary>在 Scene 视图中用四个角点编辑终点碰撞箱，对角保持固定。</summary>
    [CustomEditor(typeof(CoreLevelExit))]
    public sealed class CoreLevelExitEditor : UnityEditor.Editor
    {
        const float MinimumSideLength = 0.1f;

        void OnSceneGUI()
        {
            var exit = (CoreLevelExit)target;
            var box = exit.GetComponent<BoxCollider2D>();
            if (box == null) return;

            Matrix4x4 previousMatrix = Handles.matrix;
            Handles.matrix = exit.transform.localToWorldMatrix;

            Vector2 offset = box.offset;
            Vector2 size = box.size;
            Vector2 halfSize = size * 0.5f;
            var rectangle = new Rect(offset - halfSize, size);
            Handles.DrawSolidRectangleWithOutline(
                rectangle,
                new Color(0.2f, 0.95f, 0.55f, 0.08f),
                new Color(0.2f, 0.95f, 0.55f, 0.95f));
            Handles.Label(offset + Vector2.up * (halfSize.y + 0.35f), "终点");

            // 顺序为左下、右下、右上、左上；对角的索引差始终为 2。
            Vector3[] corners =
            {
                offset + new Vector2(-halfSize.x, -halfSize.y),
                offset + new Vector2(halfSize.x, -halfSize.y),
                offset + new Vector2(halfSize.x, halfSize.y),
                offset + new Vector2(-halfSize.x, halfSize.y)
            };

            Handles.color = new Color(0.2f, 0.95f, 0.55f, 1f);
            for (int i = 0; i < corners.Length; i++)
            {
                EditorGUI.BeginChangeCheck();
                float handleSize = HandleUtility.GetHandleSize(corners[i]) * 0.12f;
                Vector3 moved = Handles.FreeMoveHandle(
                    corners[i], handleSize, Vector3.zero, Handles.RectangleHandleCap);
                if (!EditorGUI.EndChangeCheck()) continue;

                Undo.RecordObject(box, "调整终点碰撞箱四角");
                Vector2 fixedOpposite = corners[(i + 2) % corners.Length];
                Vector2 movedCorner = moved;
                box.offset = (movedCorner + fixedOpposite) * 0.5f;
                box.size = new Vector2(
                    Mathf.Max(MinimumSideLength, Mathf.Abs(movedCorner.x - fixedOpposite.x)),
                    Mathf.Max(MinimumSideLength, Mathf.Abs(movedCorner.y - fixedOpposite.y)));
                EditorUtility.SetDirty(box);
                PrefabUtility.RecordPrefabInstancePropertyModifications(box);
                break;
            }

            Handles.matrix = previousMatrix;
        }
    }
}
