// ============================================================================
// Nightflow - Page
// What the page around the game knows about the device and the player
// ============================================================================

var NightflowPageLibrary = {

    $NightflowPage: {
        installed: false,
        wasLeft: false,

        // The fingers on the game, with their places in CSS pixels from its lower left corner.
        // Browsers give the name of a lifted finger to the next one, so each has a number too
        fingers: [],
        fingersSoFar: 0,

        install: function () {
            if (NightflowPage.installed) return;
            NightflowPage.installed = true;

            var note = function (event) {
                if (event.type === "blur" || document.visibilityState === "hidden") NightflowPage.wasLeft = true;
            };
            document.addEventListener("visibilitychange", note);
            window.addEventListener("blur", note);

            // Before Unity, which plays a frame inside the event when a finger comes down or is
            // lifted. So the game hears of every tap, even of one between two other frames
            var touches = ["touchstart", "touchmove", "touchend", "touchcancel"], first = { capture: true, passive: true };
            touches.forEach(function (name) { window.addEventListener(name, NightflowPage.follow, first); });
            Module.deinitializers.push(function () {
                document.removeEventListener("visibilitychange", note);
                window.removeEventListener("blur", note);
                touches.forEach(function (name) { window.removeEventListener(name, NightflowPage.follow, first); });
            });
        },

        // Every event has all the fingers that are down now, also those that rest
        follow: function (event) {
            var canvas = Module["canvas"], area = canvas.getBoundingClientRect(), before = NightflowPage.fingers;
            NightflowPage.fingers = Array.from(event.touches).filter(function (touch) {
                return touch.target === canvas;
            }).map(function (touch) {
                var known = before.find(function (finger) { return finger.name === touch.identifier; });
                return {
                    name: touch.identifier, number: known ? known.number : ++NightflowPage.fingersSoFar,
                    x: touch.clientX - area.left, y: area.bottom - touch.clientY
                };
            });
        }
    },

    // A finger is the main pointer of phones and tablets. A laptop with a touch screen has
    // a mouse as well, which is its main one, and starts with its keys
    NightflowPage_IsUsedWithFingers: function () {
        return window.matchMedia("(pointer: coarse)").matches ? 1 : 0;
    },

    // Whether the player has been away since the last call. Another app or tab and a locked
    // phone hide the page, which Unity does not hear of. The address bar of the browser, the
    // page around a frame and, if the browser tells, an app beside the game take the focus
    NightflowPage_WasLeft: function () {
        NightflowPage.install();
        var was = NightflowPage.wasLeft;
        NightflowPage.wasLeft = false;
        return was ? 1 : 0;
    },
    NightflowPage_WasLeft__deps: ["$NightflowPage"],

    // Three numbers for each finger: its own, and its place in heights of the game from the
    // lower left corner. Returns how many fingers there are
    NightflowPage_ReadFingers: function (numbers, most) {
        NightflowPage.install();
        if (NightflowPage.fingers.length === 0) return 0;

        var height = Module["canvas"].getBoundingClientRect().height, count = Math.min(NightflowPage.fingers.length, most);
        for (var i = 0; i < count; i++) {
            var finger = NightflowPage.fingers[i];
            HEAPF32.set([finger.number, finger.x / height, finger.y / height], (numbers >> 2) + 3 * i);
        }
        return count;
    },
    NightflowPage_ReadFingers__deps: ["$NightflowPage"]
};

autoAddDeps(NightflowPageLibrary, "$NightflowPage");
mergeInto(LibraryManager.library, NightflowPageLibrary);
