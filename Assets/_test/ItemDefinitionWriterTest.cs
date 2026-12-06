using System.Collections.Generic;
using SaiGame.Services;
using UnityEngine;

/// <summary>
/// Temporary test: generates item definition test data, shows it in the Inspector,
/// then creates each item on the server through ItemDefinitionWriter, one at a time.
/// Add it to any GameObject in a scene with SaiServer. Each run creates real items for the .env GAME_ID.
/// </summary>
public class ItemDefinitionWriterTest : MonoBehaviour
{
    private static readonly string[] Categories = { "weapon", "armor", "consumable", "material" };
    private static readonly string[] Rarities = { "common", "uncommon", "rare", "epic", "legendary" };

    [Tooltip("How many items Generate Test Data creates")]
    [SerializeField] private int itemCount = 100;
    [Tooltip("Items sent by Create Items, in order. Edit any of them before creating.")]
    [SerializeField] private List<ItemDefinitionInput> testItems = new List<ItemDefinitionInput>();
    [Tooltip("IDs created by the last run, in the same order as the test items")]
    [SerializeField] private List<string> createdIds = new List<string>();

    private ItemDefinitionWriter writer;
    private int failed;
    private int nextIndex;
    private bool running;
    private bool stopRequested;

    public bool IsRunning => this.running;
    public int Total => this.testItems.Count;
    public int Done => this.nextIndex;
    public int Created => this.createdIds.Count;
    public int Failed => this.failed;

    /// <summary>Replaces the test items with itemCount new items whose item_code is unique for this run.</summary>
    public void GenerateTestData()
    {
        string stamp = System.DateTime.Now.ToString("yyyyMMddHHmmss");
        this.testItems.Clear();
        for (int i = 0; i < this.itemCount; i++)
            this.testItems.Add(BuildInput(stamp, i));
        this.MarkDirty();
    }

    /// <summary>Creates every test item on the server, one at a time.</summary>
    public void CreateItems()
    {
        if (this.running || this.testItems.Count == 0)
            return;

        this.writer = SaiServer.Instance != null
            ? SaiServer.Instance.GetComponentInChildren<ItemDefinitionWriter>(true)
            : null;
        if (this.writer == null)
        {
            Debug.LogError("ItemDefinitionWriterTest: no ItemDefinitionWriter under SaiServer.");
            return;
        }

        this.createdIds.Clear();
        this.failed = 0;
        this.nextIndex = 0;
        this.running = true;
        this.stopRequested = false;
        this.MarkDirty();
        this.CreateNext();
    }

    public void Stop()
    {
        if (this.running)
            this.stopRequested = true;
    }

    private void CreateNext()
    {
        if (this.nextIndex >= this.testItems.Count || this.stopRequested)
        {
            this.running = false;
            Debug.Log($"ItemDefinitionWriterTest: done. Created {this.createdIds.Count}, failed {this.failed}" +
                      (this.stopRequested ? ", stopped early." : "."));
            return;
        }

        int index = this.nextIndex;
        this.writer.Create(this.testItems[index], item =>
        {
            this.createdIds.Add(item.id);
            this.nextIndex++;
            this.MarkDirty();
            this.CreateNext();
        }, error =>
        {
            this.failed++;
            this.nextIndex++;
            Debug.LogError($"ItemDefinitionWriterTest: item {index + 1} ({this.testItems[index].item_code}) failed: {error}");
            // Stop on errors that every later item would hit too.
            if (error.Contains("HTTP 422") || error.Contains("No permission") || error.Contains("TWO_FACTOR_REQUIRED"))
                this.stopRequested = true;
            this.CreateNext();
        });
    }

    private void MarkDirty()
    {
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    private static ItemDefinitionInput BuildInput(string stamp, int index)
    {
        string category = Categories[index % Categories.Length];
        bool stackable = category == "consumable" || category == "material";
        return new ItemDefinitionInput
        {
            item_code = $"test_{stamp}_{index + 1:000}",
            name = $"Test {category} {index + 1:000}",
            description = $"Created by ItemDefinitionWriterTest run {stamp}.",
            category = category,
            rarity = Rarities[index % Rarities.Length],
            base_stats = $"{{\"power\": {(index + 1) * 5}}}",
            metadata = $"{{\"source\": \"unity_test\", \"run\": \"{stamp}\"}}",
            is_stackable = stackable,
            max_stack_size = stackable ? 99 : 0,
            grid_width = 1,
            grid_height = category == "weapon" ? 2 : 1,
        };
    }
}
