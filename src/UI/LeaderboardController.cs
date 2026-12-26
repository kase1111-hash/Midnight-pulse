// Nightflow - Leaderboard Controller
// Fills the high score screen from the scores saved on this machine

using UnityEngine.UIElements;
using System.Collections.Generic;
using Nightflow.Save;

namespace Nightflow.UI
{
    /// <summary>
    /// Builds the rows of the leaderboard screen from SaveManager's local high
    /// scores and handles the mode filter tabs. Rows are only rebuilt when the
    /// screen opens or the filter changes, never per frame.
    /// </summary>
    public class LeaderboardController
    {
        private VisualElement entries;
        private Button filterAll;
        private Button filterNightflow;
        private Button filterRedline;

        // Null = every mode
        private Save.GameMode? filter;

        public void Initialize(VisualElement root)
        {
            entries = root.Q<VisualElement>("leaderboard-entries");
            filterAll = root.Q<Button>("filter-all");
            filterNightflow = root.Q<Button>("filter-nightflow");
            filterRedline = root.Q<Button>("filter-redline");

            SetupFilter(filterAll, null);
            SetupFilter(filterNightflow, Save.GameMode.Nightflow);
            SetupFilter(filterRedline, Save.GameMode.Redline);
        }

        private void SetupFilter(Button button, Save.GameMode? mode)
        {
            if (button == null) return;

            // Mouse only, like the other menus: a focused button would also be
            // pressed by the keys MenuController reads
            button.focusable = false;
            button.clicked += () =>
            {
                filter = mode;
                Refresh();
            };
        }

        /// <summary>
        /// Rebuilds the table. Call when the screen opens.
        /// </summary>
        public void Refresh()
        {
            filterAll?.EnableInClassList("active", !filter.HasValue);
            filterNightflow?.EnableInClassList("active", filter == Save.GameMode.Nightflow);
            filterRedline?.EnableInClassList("active", filter == Save.GameMode.Redline);

            if (entries == null) return;
            entries.Clear();

            var saveManager = SaveManager.Instance;
            List<HighScoreEntry> scores = saveManager != null ? saveManager.GetHighScores(filter) : null;
            if (scores == null || scores.Count == 0)
            {
                entries.Add(CreateLabel("No runs saved yet. Finish a run to set the first score.",
                    "leaderboard-message"));
                return;
            }

            for (int i = 0; i < scores.Count; i++)
            {
                if (scores[i] != null)
                    entries.Add(CreateRow(i + 1, scores[i]));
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
