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

            // Before Unity, which plays a frame as soon as a finger comes down or is lifted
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
            var canvas = Module["canvas"], area = canvas.getBoundingClientRect(), down = {};
            for (var i = 0; i < event.touches.length; i++) {
                var touch = event.touches[i];
                if (touch.target === canvas) down[touch.identifier] = touch;
            }

            NightflowPage.fingers = NightflowPage.fingers.filter(function (finger) {
                if (finger.isLifted) return true;
                if (down[finger.name]) {
                    NightflowPage.place(finger, down[finger.name], area);
                    delete down[finger.name];
                    return true;
                }
                // A tap can be over before the game has asked, which has to hear of it once
                finger.isLifted = true;
                return !finger.isKnown && event.type !== "touchcancel";
            });
            for (var name in down) {
                var finger = { name: name, number: ++NightflowPage.fingersSoFar, isKnown: false, isLifted: false };
                NightflowPage.place(finger, down[name], area);
                NightflowPage.fingers.push(finger);
            }
        },

        place: function (finger, touch, area) {
            finger.x = touch.clientX - area.left;
            finger.y = area.bottom - touch.clientY;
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

    // Four numbers for each finger: its own, its place in heights of the game from the lower
    // left corner, and 1 if it has been lifted already. Returns how many fingers there are
    NightflowPage_ReadFingers: function (numbers, most) {
        NightflowPage.install();
        if (NightflowPage.fingers.length === 0) return 0;

        var height = Module["canvas"].getBoundingClientRect().height, count = Math.min(NightflowPage.fingers.length, most);
        for (var i = 0; i < count; i++) {
            var finger = NightflowPage.fingers[i];
            finger.isKnown = true;
            HEAPF32.set([finger.number, finger.x / height, finger.y / height, finger.isLifted ? 1 : 0], (numbers >> 2) + 4 * i);
        }
        NightflowPage.fingers = NightflowPage.fingers.filter(function (finger) { return !finger.isLifted; });
        return count;
    },
    NightflowPage_ReadFingers__deps: ["$NightflowPage"]
};

autoAddDeps(NightflowPageLibrary, "$NightflowPage");
mergeInto(LibraryManager.library, NightflowPageLibrary);
