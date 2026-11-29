using UnityEditor;
using UnityEngine;

/// <summary>让 InspectorName 的中文标题同时适用于普通序列化字段。</summary>
[CustomPropertyDrawer(typeof(InspectorNameAttribute))]
public sealed class InspectorNameDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        var inspectorName = (InspectorNameAttribute)attribute;
        EditorGUI.PropertyField(
            position,
            property,
            new GUIContent(inspectorName.displayName, label.tooltip),
            true);
    }
}
