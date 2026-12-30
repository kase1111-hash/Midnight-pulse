// Nightflow - Phone Layout
// Makes the display and the menus large enough for a small screen

using UnityEngine;
using UnityEngine.UIElements;

namespace Nightflow.UI
{
    /// <summary>
    /// The display is 860 units high in every other window. On a phone held sideways that
    /// makes a unit so small that nobody can read the letters or hit a button, and one held
    /// upright has too few of them side by side. So on a screen that is used with fingers a
    /// unit has a smallest size, and a phone held upright is about 480 units wide.
    /// NightflowTouch.uss arranges everything for that, with the classes that are set here.
    ///
    /// Sizes are CSS pixels, as in a web page: they look about equally large on every
    /// device, however many real pixels each of them has.
    /// </summary>
    public sealed class PhoneLayout
    {
        /// <summary>The smallest letters are 14 units, which are 11 CSS pixels then.</summary>
        private const float SmallestUnit = 0.8f;

        /// <summary>Units that a window should be wide, if that does not make them too small.</summary>
        private const float GoodWidth = 480f;

        /// <summary>
        /// Units without which something would not fit into the arrangement for a phone held
        /// sideways, and into the one for a phone held upright.
        /// </summary>
        private static readonly Vector2 SidewaysNeeds = new Vector2(800f, 360f);
        private static readonly Vector2 UprightNeeds = new Vector2(400f, 490f);

        /// <summary>
        /// Units wide from which on nothing has to be arranged differently, in a window that
        /// is as high as usual. The display fills all of that height, and its signs at the
        /// lower edge need room between the driving buttons.
        /// </summary>
        private const float RoomForAll = 1040f;

        private const float DotsPerInch = 96f;      // of CSS pixels

        private VisualElement root;
        private PanelSettings panelSettings;
        private Vector2Int regular;

        /// <summary>Whether the player has turned the phone or tablet since the last frame.</summary>
        public bool Turned { get; private set; }

        // What the layout was last made for
        private bool handheld;
        private int width;
        private int height;
        private float density;

        public void Initialize(VisualElement root, PanelSettings panelSettings)
        {
            this.root = root;
            this.panelSettings = panelSettings;
            regular = panelSettings.referenceResolution;
        }

        /// <summary>Call every frame: the player can turn the phone, or go on with a controller.</summary>
        /// <param name="usedWithFingers">Whether this is a phone or a tablet, or used like one.</param>
        public void Update(bool usedWithFingers)
        {
            // In a browser this is 96 times the real pixels of a CSS pixel
            float dpi = Screen.dpi;
            Update(usedWithFingers, Screen.width, Screen.height, dpi > 0f ? dpi / DotsPerInch : 1f);
        }

        /// <param name="usedWithFingers">See above.</param>
        /// <param name="windowWidth">In real pixels.</param>
        /// <param name="windowHeight">In real pixels.</param>
        /// <param name="pixelDensity">How many real pixels a CSS pixel is wide.</param>
        public void Update(bool usedWithFingers, int windowWidth, int windowHeight, float pixelDensity)
        {
            Turned = false;
            if (usedWithFingers == handheld && windowWidth == width && windowHeight == height && pixelDensity == density)
                return;

            Turned = usedWithFingers && handheld && (windowWidth > windowHeight) != (width > height);
            handheld = usedWithFingers;
            width = windowWidth;
            height = windowHeight;
            density = pixelDensity;

            Vector2 window = new Vector2(width, height) / density;
            int unitsHigh = handheld ? UnitsHigh(window, regular.y) : regular.y;
            float unitsWide = (float)width / height * unitsHigh;
            // The panel is as high as this in every window (see NightflowSetupWizard)
            panelSettings.referenceResolution = new Vector2Int(regular.x, unitsHigh);

            bool small = handheld && (unitsHigh < regular.y || unitsWide < RoomForAll);
            bool sideways = IsSideways(window);
            SetClasses(root, small, sideways);
            // The open list of a drop-down is not part of the document
            SetClasses(root.panel.visualTree, small, sideways);
        }

        /// <summary>Puts the asset back as it was: in the editor it would stay changed.</summary>
        public void Restore()
        {
            if (panelSettings != null)
                panelSettings.referenceResolution = regular;
        }

        /// <summary>How many units high a window of this size (CSS pixels) is on a screen that is used with fingers.</summary>
        public static int UnitsHigh(Vector2 window, int regular)
        {
            // As large as on any other screen, unless a window held upright is too narrow for that
            float unit = Mathf.Min(window.y / regular, window.x / GoodWidth);
            unit = Mathf.Max(unit, SmallestUnit);
            unit = Mathf.Min(unit, LargestUnit(window, IsSideways(window) ? SidewaysNeeds : UprightNeeds));
            return Mathf.Max(Mathf.RoundToInt(window.y / unit), 1);
        }

        /// <summary>
        /// Half of the screen of a phone held upright, beside another app, is a little wider
        /// than high. That is too narrow for two columns.
        /// </summary>
        private static bool IsSideways(Vector2 window)
        {
            return window.x >= window.y &&
                   LargestUnit(window, SidewaysNeeds) >= Mathf.Min(LargestUnit(window, UprightNeeds), SmallestUnit);
        }

        private static float LargestUnit(Vector2 window, Vector2 needs) => Mathf.Min(window.x / needs.x, window.y / needs.y);

        private void SetClasses(VisualElement element, bool small, bool sideways)
        {
            element.EnableInClassList("handheld", handheld);
            element.EnableInClassList("small", small);
            element.EnableInClassList("short", small && sideways);
            element.EnableInClassList("narrow", small && !sideways);
        }
    }
}
