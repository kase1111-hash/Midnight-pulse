// ============================================================================
// Nightflow - Browser Audio Output
// Tunnel echo, limiter and hidden-tab silence behind Unity's audio
// ============================================================================
//
// Unity connects every sound straight to the destination of its AudioContext:
//
//   sound -> volume -> (panner) -> destination
//
// This library answers with a bus of its own when Unity asks for that
// destination, so that everything passes through:
//
//   world sounds --+--------------------+--> master -> limiter -> speakers
//                  +--> echo (tunnels) -+
//   music, interface -------------------+
//
// Which bus a sound gets depends on its clip: stereo clips are music and
// interface sounds and stay dry, mono clips are in the world.
//
// Unity's own graph is left alone. If anything here fails, the sounds go to
// the speakers as they always did.

var NightflowAudioLibrary = {
    $NightflowAudio: {
        context: null,
        master: null,
        echo: null,

        // Noise that dies away: what a long concrete tube does to a click
        createTunnel: function (context) {
            var seconds = 2.2, rate = context.sampleRate;
            var length = Math.floor(seconds * rate);
            var impulse = context.createBuffer(2, length, rate);
            for (var c = 0; c < 2; c++) {
                var samples = impulse.getChannelData(c);
                var soft = 0;
                for (var i = 0; i < length; i++) {
                    var t = i / rate;
                    // The walls swallow the high notes first
                    var bright = 0.08 + 0.5 * Math.exp(-t / 0.35);
                    soft += bright * ((Math.random() * 2 - 1) - soft);
                    samples[i] = soft * Math.exp(-t / 0.45) * Math.min(1, i / (0.004 * rate));
                }
                // The first reflections off the walls and the ceiling
                [0.011, 0.019, 0.031, 0.047].forEach(function (time, n) {
                    var at = Math.floor((time + c * 0.0023) * rate);
                    samples[at] += (n % 2 ? -0.5 : 0.6) / (1 + n * 0.4);
                });
            }
            var convolver = context.createConvolver();
            convolver.buffer = impulse;
            return convolver;
        },

        install: function (context) {
            var speakers = context.destination;

            var master = context.createGain();
            var limiter = context.createDynamicsCompressor();
            limiter.threshold.value = -9;
            limiter.knee.value = 6;
            limiter.ratio.value = 20;
            limiter.attack.value = 0.002;
            limiter.release.value = 0.18;
            // Browsers make up for the limiting with extra gain: take it back out
            var trim = context.createGain();
            trim.gain.value = 0.6;
            master.connect(limiter);
            limiter.connect(trim);
            trim.connect(speakers);

            var world = context.createGain();
            var echo = context.createGain();
            echo.gain.value = 0;
            world.connect(master);
            world.connect(echo);
            var tunnel = NightflowAudio.createTunnel(context);
            echo.connect(tunnel);
            tunnel.connect(master);

            // Unity creates a source and, in the same breath, asks for the
            // destination to connect it to
            var latest = null;
            var createBufferSource = context.createBufferSource;
            context.createBufferSource = function () {
                latest = createBufferSource.call(context);
                return latest;
            };
            // Recordings that stay compressed come this way: they are played dry
            var createMediaElementSource = context.createMediaElementSource;
            context.createMediaElementSource = function (element) {
                latest = null;
                return createMediaElementSource.call(context, element);
            };
            Object.defineProperty(context, 'destination', {
                configurable: true,
                get: function () {
                    var buffer = latest && latest.buffer;
                    return buffer && buffer.numberOfChannels === 1 ? world : master;
                }
            });

            NightflowAudio.context = context;
            NightflowAudio.master = master;
            NightflowAudio.echo = echo;
        },

        // The game stands still in a hidden tab, but its loops would drone on
        followVisibility: function () {
            var context = NightflowAudio.context;
            var level = document.visibilityState === 'hidden' ? 0 : 1;
            NightflowAudio.master.gain.cancelScheduledValues(context.currentTime);
            NightflowAudio.master.gain.setTargetAtTime(level, context.currentTime, level ? 0.15 : 0.02);
            // An iPhone has stopped the sound in the meantime
            if (level)
                NightflowAudio.wake();
        },

        // Browsers keep sound off until the player does something. Unity only
        // listens for mouse buttons and touches going down; Safari wants a
        // finished click or tap, and a keyboard player never uses either
        wake: function () {
            var context = NightflowAudio.context;
            if (context.state !== 'running' && context.state !== 'closed')
                context.resume().catch(function () { });
        }
    },

    NightflowAudio_Install__deps: ['$NightflowAudio', '$WEBAudio'],
    NightflowAudio_Install: function () {
        if (NightflowAudio.context || !WEBAudio.audioWebEnabled || !WEBAudio.audioContext)
            return;

        try {
            NightflowAudio.install(WEBAudio.audioContext);

            var wakeEvents = ['keydown', 'click', 'touchend'];
            document.addEventListener('visibilitychange', NightflowAudio.followVisibility);
            wakeEvents.forEach(function (name) { window.addEventListener(name, NightflowAudio.wake, true); });
            NightflowAudio.followVisibility();

            Module.deinitializers.push(function () {
                document.removeEventListener('visibilitychange', NightflowAudio.followVisibility);
                wakeEvents.forEach(function (name) { window.removeEventListener(name, NightflowAudio.wake, true); });
            });
        } catch (error) {
            console.warn('Sound effects of the output are off: ' + error);
        }
    },

    // Unity's own idea of it: this decides whether it plays a sound or queues it
    NightflowAudio_IsRunning__deps: ['$WEBAudio'],
    NightflowAudio_IsRunning: function () {
        return WEBAudio.contextIsRunning ? 1 : 0;
    },

    NightflowAudio_SetEcho__deps: ['$NightflowAudio'],
    NightflowAudio_SetEcho: function (amount) {
        if (NightflowAudio.echo)
            NightflowAudio.echo.gain.setTargetAtTime(0.55 * amount, NightflowAudio.context.currentTime, 0.05);
    }
};

autoAddDeps(NightflowAudioLibrary, '$NightflowAudio');
mergeInto(LibraryManager.library, NightflowAudioLibrary);
