using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(FuelDispenser))]
public class FuelDispenserEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var dispenser = (FuelDispenser)target;

        serializedObject.Update();
        SyncLevers(dispenser);

        EditorGUILayout.LabelField("Levers", EditorStyles.boldLabel);
        // Read-only: the list is discovered from children, so editing it by hand would just be overwritten
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("levers"), true);
        }
        DrawStartingLeverDropdown();

        EditorGUILayout.Space();
        DrawPropertiesExcluding(serializedObject, "m_Script", "levers", "startingLever");
        serializedObject.ApplyModifiedProperties();
    }

    // Rewrites the serialized lever list whenever the children differ from it. Runs on every
    // inspector repaint, so adding, removing or reordering levers shows up immediately.
    private void SyncLevers(FuelDispenser dispenser)
    {
        FuelDispenserLever[] found = dispenser.FindLevers();
        SerializedProperty leversProp = serializedObject.FindProperty("levers");

        bool changed = leversProp.arraySize != found.Length;
        for (int i = 0; !changed && i < found.Length; i++)
        {
            changed = leversProp.GetArrayElementAtIndex(i).objectReferenceValue != found[i];
        }
        if (!changed) return;

        leversProp.arraySize = found.Length;
        for (int i = 0; i < found.Length; i++)
        {
            leversProp.GetArrayElementAtIndex(i).objectReferenceValue = found[i];
        }
    }

    private void DrawStartingLeverDropdown()
    {
        SerializedProperty leversProp = serializedObject.FindProperty("levers");
        SerializedProperty startingProp = serializedObject.FindProperty("startingLever");

        if (leversProp.arraySize == 0)
        {
            EditorGUILayout.HelpBox(
                $"No {nameof(FuelDispenserLever)} found in children. Add one to each lever pivot.",
                MessageType.Warning);
            startingProp.objectReferenceValue = null;
            return;
        }

        var levers = Enumerable.Range(0, leversProp.arraySize)
            .Select(i => leversProp.GetArrayElementAtIndex(i).objectReferenceValue as FuelDispenserLever)
            .ToList();
        var names = levers
            .Select(l => l.Fuel != null ? $"{l.name} ({l.Fuel.name})" : $"{l.name} (no fuel)")
            .ToArray();

        // A missing or stale selection falls back to the first lever, so there's always a valid start
        int currentIndex = Mathf.Max(0, levers.IndexOf(startingProp.objectReferenceValue as FuelDispenserLever));
        int selected = EditorGUILayout.Popup(
            new GUIContent("Starting Lever", "Lever the holder starts under."), currentIndex, names);

        if (startingProp.objectReferenceValue != levers[selected])
        {
            startingProp.objectReferenceValue = levers[selected];
        }
    }
}
