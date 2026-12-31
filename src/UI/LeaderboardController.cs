// Nightflow - Leaderboard Controller
// Fills the high score screen from the scores saved on this machine

using UnityEngine;
using UnityEngine.UIElements;
using System.Collections.Generic;
using Nightflow.Input;
using Nightflow.Save;

namespace Nightflow.UI
{
    /// <summary>
    /// Builds the rows of the leaderboard screen from SaveManager's local high
    /// scores and handles the mode filter tabs and the keys. Rows are only rebuilt
    /// when the screen opens or the filter changes, never per frame.
    /// </summary>
    public class LeaderboardController
    {
        private VisualElement entries;
        private Button filterAll;
        private Button filterNightflow;
        private Button filterRedline;

        // Null = every mode
        private Save.GameMode? filter;

        private RowSelection selection;

        public void Initialize(VisualElement root)
        {
            entries = root.Q<VisualElement>("leaderboard-entries");
            filterAll = root.Q<Button>("filter-all");
            filterNightflow = root.Q<Button>("filter-nightflow");
            filterRedline = root.Q<Button>("filter-redline");

            SetupFilter(filterAll, null);
            SetupFilter(filterNightflow, Save.GameMode.Nightflow);
            SetupFilter(filterRedline, Save.GameMode.Redline);

            selection = new RowSelection(root.Q("leaderboard-overlay"), root.Q("leaderboard-filters"), null,
                root.Q("leaderboard-footer"));
        }

        private void SetupFilter(Button button, Save.GameMode? mode)
        {
            if (button == null) return;

            button.clicked += () =>
            {
                filter = mode;
                Refresh();
            };
        }

        /// <summary>
        /// To be called when the screen opens: on BACK, so Enter alone leaves it.
        /// </summary>
        public void Open()
        {
            Refresh();
            selection.SelectButtons();
        }

        public void UseKeys(in MenuKeys keys) => selection.Use(keys);

        /// <summary>
        /// Rebuilds the table.
        /// </summary>
        private void Refresh()
        {
            filterAll?.EnableInClassList("active", !filter.HasValue);
            filterNightflow?.EnableInClassList("active", filter == Save.GameMode.Nightflow);
            filterRedline?.EnableInClassList("active", filter == Save.GameMode.Redline);

            var saveManager = SaveManager.Instance;
            if (saveManager != null)
                ShowRuns(saveManager.GetHighScores(filter), places: saveManager.GetHighScores().Count);
            else
                ShowRuns(new List<HighScoreEntry>(), places: 0);
        }

        /// <summary>
        /// Fills the table with these runs, the best one first, and keeps room for as
        /// many as ALL shows. The screen has the same size with every filter then, and
        /// the filters stay where they are.
        /// </summary>
        private void ShowRuns(List<HighScoreEntry> runs, int places)
        {
            if (entries == null) return;
            entries.Clear();

            if (runs.Count == 0)
            {
                entries.Add(CreateLabel("No runs saved yet. Finish a run to set the first score.",
                    "leaderboard-message"));
            }

            for (int i = 0; i < Mathf.Max(runs.Count, places); i++)
            {
                VisualElement row = CreateRow(i + 1, i < runs.Count ? runs[i] : new HighScoreEntry());
                row.visible = i < runs.Count;
                entries.Add(row);
            }
        }

        private static VisualElement CreateRow(int rank, HighScoreEntry score)
        {
            var row = new VisualElement();
            row.AddToClassList("leaderboard-entry");
            if (rank <= 3)
                row.AddToClassList($"rank-{rank}");

            row.Add(CreateLabel(rank.ToString(), "entry-rank"));
            row.Add(CreateLabel(score.Initials, "entry-initials"));

            var badge = CreateLabel(score.Mode.ToString().ToUpperInvariant(), "entry-mode-badge");
            badge.AddToClassList(ModeClass(score.Mode));
            row.Add(badge);

            row.Add(CreateLabel(score.Score.ToString("N0"), "entry-score"));

            var stats = new VisualElement();
            stats.AddToClassList("entry-stats");
            stats.Add(CreateLabel(SpeedDisplay.FormatMs(score.MaxSpeed), "entry-speed"));
            stats.Add(CreateLabel($"{score.Distance / 1000f:F2} km", "entry-distance"));
            row.Add(stats);

            return row;
        }

        private static string ModeClass(Save.GameMode mode)
        {
            return mode switch
            {
                Save.GameMode.Redline => "redline",
                Save.GameMode.Ghost => "ghost",
                Save.GameMode.Freeflow => "freeflow",
                _ => "nightflow"
            };
        }

        private static Label CreateLabel(string text, string styleClass)
        {
            var label = new Label(text);
            label.AddToClassList(styleClass);
            return label;
        }
    }
}
