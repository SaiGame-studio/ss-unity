using UnityEditor;
using UnityEngine;

/// <summary>Temporary test Inspector: buttons to generate the test data and create the items.</summary>
[CustomEditor(typeof(ItemDefinitionWriterTest))]
public class ItemDefinitionWriterTestEditor : Editor
{
    public override bool RequiresConstantRepaint() => ((ItemDefinitionWriterTest)this.target).IsRunning;

    public override void OnInspectorGUI()
    {
        ItemDefinitionWriterTest test = (ItemDefinitionWriterTest)this.target;

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(test.IsRunning))
        {
            if (GUILayout.Button("Generate Test Data"))
            {
                Undo.RecordObject(test, "Generate Test Data");
                test.GenerateTestData();
            }
            using (new EditorGUI.DisabledScope(test.Total == 0))
            {
                if (GUILayout.Button("Create Items"))
                    test.CreateItems();
            }
        }
        using (new EditorGUI.DisabledScope(!test.IsRunning))
        {
            if (GUILayout.Button("Stop"))
                test.Stop();
        }
        EditorGUILayout.EndHorizontal();

        if (test.IsRunning || test.Done > 0)
        {
            Rect bar = EditorGUILayout.GetControlRect();
            float progress = test.Total == 0 ? 0f : (float)test.Done / test.Total;
            EditorGUI.ProgressBar(bar, progress, $"{test.Done}/{test.Total}  created {test.Created}, failed {test.Failed}");
        }

        EditorGUILayout.Space();
        this.DrawDefaultInspector();
    }
}
