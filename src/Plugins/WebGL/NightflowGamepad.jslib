// ============================================================================
// Nightflow - Browser Gamepad
// Buttons, triggers and vibration straight from the browser
// ============================================================================
//
// Unity gives the buttons of a browser's gamepad the numbers they have on
// Windows, and leaves out the triggers and the D-pad, which are axes there. Here
// they come as the browser reports them (W3C "standard" mapping), the triggers
// with how far they are pressed.
//
// Vibration: Chrome, Edge and Safari have vibrationActuator, with a motor each
// for blows and for texture. Firefox has hapticActuators, where one motor does
// both. Pads without either are left alone, and so is a second pad that nobody
// is holding.

var NightflowGamepadLibrary = {
    $NightflowPads: {
        inUse: -1,   // index of the pad that was last touched

        connected: function () {
            try {
                var pads = navigator.getGamepads ? navigator.getGamepads() : [];
                return Array.prototype.filter.call(pads, function (pad) { return pad && pad.connected; });
            } catch (e) {
                return [];   // a frame without permission
            }
        },

        // Only the axes of the standard mapping are sticks; others can be
        // triggers, which rest at -1
        isTouched: function (pad) {
            return pad.buttons.some(function (button) { return button.pressed || button.value > 0.2; }) ||
                (pad.mapping === 'standard' && pad.axes.some(function (axis) { return Math.abs(axis) > 0.2; }));
        },

        vibrate: function (pad, strong, weak, milliseconds) {
            try {
                var motors = pad.vibrationActuator;
                var done = null;
                if (motors && motors.playEffect) {
                    done = motors.playEffect('dual-rumble', {
                        startDelay: 0,
                        duration: milliseconds,
                        strongMagnitude: strong,
                        weakMagnitude: weak
                    });
                } else if (pad.hapticActuators && pad.hapticActuators.length) {
                    done = pad.hapticActuators[0].pulse(Math.max(strong, weak), milliseconds);
                }
                if (done && done.catch) done.catch(function () { });
            } catch (e) { /* a pad that cannot do it */ }
        }
    },

    // Writes how far each button is pressed (0 to 1) on whichever pad presses it
    // most. Called every frame.
    NightflowGamepad_Read: function (values, count) {
        var pads = NightflowPads.connected();
        for (var i = 0; i < count; i++) {
            var value = 0;
            for (var p = 0; p < pads.length; p++) {
                var button = pads[p].buttons[i];
                if (button) value = Math.max(value, button.value || (button.pressed ? 1 : 0));
            }
            HEAPF32[(values >> 2) + i] = value;
        }

        var touched = pads.filter(NightflowPads.isTouched);
        var stillInUse = touched.some(function (pad) { return pad.index === NightflowPads.inUse; });
        if (touched.length && !stillInUse) NightflowPads.inUse = touched[0].index;
    },
    NightflowGamepad_Read__deps: ['$NightflowPads'],

    // Each call lasts a moment, so a pad that is swapped for another falls silent
    NightflowGamepad_Vibrate: function (strong, weak, milliseconds) {
        NightflowPads.connected().forEach(function (pad) {
            if (pad.index === NightflowPads.inUse)
                NightflowPads.vibrate(pad, strong, weak, strong + weak > 0 ? milliseconds : 1);
        });
    },
    NightflowGamepad_Vibrate__deps: ['$NightflowPads']
};

mergeInto(LibraryManager.library, NightflowGamepadLibrary);
