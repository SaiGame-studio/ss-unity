using UnityEditor;
using UnityEngine;

namespace SaiGame.Services
{
    [CustomEditor(typeof(MatchEvents))]
    public class MatchEventsEditor : Editor
    {
        private static readonly Color SendColor = new Color(0.4f, 1f, 0.6f);

        private MatchEvents matchEvents;
        private string status = "No event sent yet";
        private bool? succeeded;

        private void OnEnable()
        {
            this.matchEvents = (MatchEvents)target;
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            this.DrawCountedField(serializedObject.FindProperty("eventType"), "event type", MatchEvents.MaxEventTypeLength, MatchEvents.ToEventType);
            this.DrawCountedField(serializedObject.FindProperty("eventContent"), "event content", MatchEvents.MaxEventContentLength, MatchEvents.ToEventContent);
            serializedObject.ApplyModifiedProperties();

            string key = this.matchEvents.EventKey;
            EditorGUILayout.LabelField("event key", key.Length == 0 ? "-" : key);

            Matchmaking matchmaking = this.matchEvents.GetComponent<Matchmaking>();
            string matchId = matchmaking != null ? matchmaking.CurrentState?.match_id : null;
            EditorGUILayout.LabelField("match", string.IsNullOrEmpty(matchId) ? "-" : matchId);

            using (new EditorGUI.DisabledScope(!Application.isPlaying || string.IsNullOrEmpty(matchId) || key.Length == 0))
            {
                Color previous = GUI.backgroundColor;
                GUI.backgroundColor = SendColor;
                if (GUILayout.Button("Send Event"))
                {
                    this.status = "Sending...";
                    this.succeeded = null;
                    this.matchEvents.SendEvent(
                        e => { this.status = $"Stored, sent by seats {string.Join(", ", e.approved_by ?? new string[0])}"; this.succeeded = true; Repaint(); },
                        error => { this.status = error; this.succeeded = false; Repaint(); });
                }
                GUI.backgroundColor = previous;
            }

            Color text = GUI.contentColor;
            if (this.succeeded.HasValue) GUI.contentColor = this.succeeded.Value ? SendColor : new Color(1f, 0.45f, 0.45f);
            EditorGUILayout.LabelField("status", this.status, EditorStyles.wordWrappedLabel);
            GUI.contentColor = text;

            MatchEventResponse last = this.matchEvents.LastEvent;
            if (last != null && !string.IsNullOrEmpty(last.event_id))
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("last sent", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("event key", last.event_key);
                EditorGUILayout.LabelField("proposed by", last.proposed_by);
                EditorGUILayout.LabelField("sent by seats", string.Join(", ", last.approved_by ?? new string[0]));
            }
        }

        // One-line input with a live character count; clean turns the typed text into a valid
        // value (for content: line breaks become spaces) and cuts it at the limit.
        private void DrawCountedField(SerializedProperty property, string label, int max, System.Func<string, string> clean)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            string value = EditorGUILayout.TextField(new GUIContent(label, property.tooltip), property.stringValue);
            if (EditorGUI.EndChangeCheck()) property.stringValue = clean(value);
            int count = property.stringValue?.Length ?? 0;
            // Zero-padded to the width of the limit, so 5 of 20 shows 05/20 and the label never jumps.
            string digits = max.ToString().Length.ToString();
            EditorGUILayout.LabelField($"{count.ToString("D" + digits)}/{max}", EditorStyles.miniLabel, GUILayout.Width(40));
            EditorGUILayout.EndHorizontal();
        }
    }
}
