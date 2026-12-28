
// GNOME 42 and 46 use different loaders. Both run this same bridge.
// Only a trusted, user-selected launcher is executed. No shell, shared
// listening socket, global key logger or on-disk pointer history.
class MochiBridge {
    enable() {
        if (!Meta.is_wayland_compositor())
            return;
        this._signals = [];
        this._recorders = new Map();
        this._clock = 0;
        this._child = null;
        this._hidden = false;
        this._requested = null;
        this._private = false;
        this._shotUntil = 0;
        this._tracker = global.backend?.get_cursor_tracker?.() ??
            Meta.CursorTracker.get_for_display(global.display);
        const runtime = GLib.build_filenamev([GLib.get_user_runtime_dir(), 'mochi-cursor']);
        GLib.mkdir_with_parents(runtime, 0o700);
        this._active = Gio.File.new_for_path(GLib.build_filenamev([runtime, 'active']));
        this._launcher = GLib.build_filenamev([GLib.get_user_config_dir(), 'mochi-cursor', 'launcher']);

        this._image = new Clutter.Image();
        this._actor = new Clutter.Actor({reactive: false, visible: false, content: this._image});
        Main.uiGroup.add_child(this._actor);

        this._button = new PanelMenu.Button(0, 'Mochi & the Dot');
        this._button.add_child(new St.Label({
            text: '🐾', y_align: Clutter.ActorAlign.CENTER,
        }));
        this._button.menu.addAction('開啟糯米貓設定', () => this._start(true));
        this._button.menu.addAction('暫停或繼續    Ctrl + Alt + M', () => {
            if (this._child)
                this._command = 2;
            else
                this._start(false);
        });
        this._button.menu.addAction('結束糯米貓', () => {
            this._forget();
            this._hide();
            this._command = 3;
        });
        Main.panel.addToStatusArea('mochi-the-dot', this._button);

        this._watch = this._active.monitor_file(Gio.FileMonitorFlags.NONE, null);
        this._on(this._watch, 'changed', () => {
            if (this._launchTimer)
                GLib.source_remove(this._launchTimer);
            this._launchTimer = GLib.timeout_add(GLib.PRIORITY_DEFAULT, 160, () => {
                this._launchTimer = 0;
                if (this._active.query_exists(null))
                    this._start(true);
                else if (this._child)
                    this._command = 3;
                return GLib.SOURCE_REMOVE;
            });
        });
        this._on(Main.sessionMode, 'updated', () => {
            if (this._locked())
                this._hide();
        });
        this._captureSignals();
        if (this._active.query_exists(null))
            this._start(false);
    }

    _locked() {
        return Main.sessionMode.isLocked || Main.sessionMode.isGreeter;
    }

    _on(obj, name, callback) {
        this._signals.push([obj, obj.connect(name, callback)]);
    }

    _captureSignals() {
        // GNOME captures the stage *before* the screenshot UI becomes
        // visible. Hide our actor first, then let GNOME open it normally.
        const ui = Main.screenshotUI;
        if (ui?.open) {
            const open = ui.open;
            this._oldOpen = open;
            const bridge = this;
            this._ourOpen = function (...args) {
                if (bridge._private && bridge._actor) {
                    bridge._shotUntil = GLib.get_monotonic_time() + 500000;
                    bridge._hide();
                }
                return open.apply(this, args);
            };
            ui.open = this._ourOpen;
        }
        const controller = global.backend?.get_remote_access_controller?.();
        if (controller) {
            this._on(controller, 'new-handle', (_, handle) => {
                this._recorders.set(handle, handle.connect('stopped', () => {
                    handle.disconnect(this._recorders.get(handle));
                    this._recorders.delete(handle);
                }));
                if (this._private)
                    this._hide();
            });
        }
    }

    _capturing() {
        return this._private && (Main.screenshotUI?.visible ||
            Main.screenshotUI?.screencast_in_progress ||
            Main.screenshotUI?._openingCoroutineInProgress ||
            this._recorders.size || GLib.get_monotonic_time() < this._shotUntil);
    }

    _watchVolume() {
        const mixer = Volume.getMixerControl?.();
        if (!mixer)
            return;
        const attach = () => {
            this._dropSink();
            const sink = mixer.get_default_sink();
            if (sink) {
                this._sink = sink;
                const notify = () => { this._volume = 1; };
                this._sinkIds = [sink.connect('notify::volume', notify),
                    sink.connect('notify::is-muted', notify)];
            }
        };
        this._on(mixer, 'default-sink-changed', attach);
        attach();
    }

    _dropSink() {
        if (this._sink) {
            for (const id of this._sinkIds ?? [])
                this._sink.disconnect(id);
            this._sink = null;
        }
    }

    _start(openSettings) {
        if (this._locked())
            return;
        if (this._child) {
            if (openSettings && this._command !== 3)
                this._command = 1;
            return;
        }
        try {
            const [ok, bytes] = GLib.file_get_contents(this._launcher);
            const path = new TextDecoder().decode(bytes).replace(/[\r\n]+$/, '');
            if (!ok || !GLib.path_is_absolute(path) || /[\r\n\0]/.test(path) ||
                !GLib.file_test(path, GLib.FileTest.IS_REGULAR) ||
                !GLib.file_test(path, GLib.FileTest.IS_EXECUTABLE))
                throw new Error('Missing executable');
            const child = Gio.Subprocess.new([path, '--shell-bridge'],
                Gio.SubprocessFlags.STDIN_PIPE | Gio.SubprocessFlags.STDOUT_PIPE);
            this._child = child;
            this._out = new Gio.DataOutputStream({base_stream: child.get_stdin_pipe()});
            this._in = new Gio.DataInputStream({base_stream: child.get_stdout_pipe()});
            this._in.set_buffer_size(65536);
            this._requested = null;
            this._command = openSettings ? 1 : 0;
            this._wheel = this._horizontal = this._volume = this._tap = 0;
            this._wheelX = this._wheelY = this._busyUntil = this._lastCursor = 0;
            this._busyCount = 0;

            this._runningSignals = this._signals.length;
            this._on(global.stage, 'captured-event', (_, event) => this._pointerEvent(event));
            this._on(this._tracker, 'visibility-changed', () => {
                if (this._hidden && this._tracker.get_pointer_visible())
                    this._tracker.set_pointer_visible(false);
            });
            this._on(this._tracker, 'cursor-changed', () => {
                // Wayland has no "busy" bit. Only infer an animated cursor if
                // its image changes repeatedly without pointer movement.
                const now = GLib.get_monotonic_time();
                const [x, y] = global.get_pointer();
                if (x !== this._cx || y !== this._cy || now - this._lastCursor > 230000)
                    this._busyCount = 0;
                if (now - this._lastCursor >= 12000 && ++this._busyCount >= 4)
                    this._busyUntil = now + 270000;
                this._cx = x;
                this._cy = y;
                this._lastCursor = now;
            });
            try {
                this._watchVolume();
                this._key = global.display.grab_accelerator('<Control><Alt>m',
                    Meta.KeyBindingFlags.NONE);
                if (this._key) {
                    const name = Meta.external_binding_name_for_action(this._key);
                    Main.wm.allowKeybinding(name, Shell.ActionMode.NORMAL | Shell.ActionMode.OVERVIEW);
                    this._on(global.display, 'accelerator-activated', (_, action) => {
                        if (action === this._key && !this._locked() && this._command !== 3)
                            this._command = 2;
                    });
                }
            } catch (e) {
                logError(e, 'Mochi optional controls');
            }

            child.wait_async(null, (proc, result) => {
                try { proc.wait_finish(result); } catch (e) { logError(e); }
                if (this._child === proc)
                    this._stop(true);
            });
            this._clock = GLib.timeout_add(GLib.PRIORITY_DEFAULT, 16, () => {
                try {
                    this._tick();
                    return GLib.SOURCE_CONTINUE;
                } catch (e) {
                    this._clock = 0;
                    this._fail(e);
                    return GLib.SOURCE_REMOVE;
                }
            });
        } catch (e) {
            this._fail(e);
        }
    }

    _pointerEvent(event) {
        if (this._locked())
            return Clutter.EVENT_PROPAGATE;
        switch (event.type()) {
        case Clutter.EventType.BUTTON_PRESS: {
            const button = event.get_button();
            this._tap |= button === 1 ? 1 : button === 3 ? 2 : button === 2 ? 4 : 0;
            break;
        }
        case Clutter.EventType.SCROLL: {
            const dir = event.get_scroll_direction();
            const D = Clutter.ScrollDirection;
            if (dir === D.SMOOTH) {
                const [x, y] = event.get_scroll_delta();
                this._wheelX += x;
                this._wheelY -= y;
                if (Math.abs(this._wheelX) >= .8) {
                    this._horizontal += Math.sign(this._wheelX);
                    this._wheelX = 0;
                }
                if (Math.abs(this._wheelY) >= .8) {
                    this._wheel += Math.sign(this._wheelY);
                    this._wheelY = 0;
                }
            } else {
                this._wheel += dir === D.UP ? 1 : dir === D.DOWN ? -1 : 0;
                this._horizontal += dir === D.RIGHT ? 1 : dir === D.LEFT ? -1 : 0;
            }
            break;
        }
        }
        return Clutter.EVENT_PROPAGATE;
    }

    _tick() {
        const now = GLib.get_monotonic_time();
        if (this._locked() || this._capturing())
            this._hide();
        if (this._requested !== null) {
            // Never leave the pointer hidden if the renderer stalls.
            if (now - this._requested > 240000)
                this._hide();
            if (now - this._requested > 15000000)
                throw new Error('Mochi renderer timed out');
            return;
        }
        if (this._locked())
            return;
        const [x, y, mods] = global.get_pointer();
        const m = Main.layoutManager.monitors.find(r =>
            x >= r.x && x < r.x + r.width && y >= r.y && y < r.y + r.height)
            ?? Main.layoutManager.primaryMonitor;
        if (!m)
            return;
        const M = Clutter.ModifierType;
        const buttons = this._tap | (mods & M.BUTTON1_MASK ? 1 : 0) |
            (mods & M.BUTTON3_MASK ? 2 : 0) | (mods & M.BUTTON2_MASK ? 4 : 0);
        const fields = [x, y, m.x, m.y, m.width, m.height, m.geometry_scale || 1, buttons,
            Math.sign(this._wheel), Math.sign(this._horizontal), this._volume, this._command,
            this._busyUntil > now ? 1 : 0];
        if (this._command === 3)
            this._hide();
        this._wheel = this._horizontal = this._volume = this._tap = this._command = 0;
        this._requested = now;
        // Only one pipe request in flight, with a tiny fixed-size input.
        this._out.put_string(fields.map(Math.round).join(' ') + '\n', null);
        this._in.read_line_async(GLib.PRIORITY_DEFAULT, null, (stream, result) => {
            try {
                const [line] = stream.read_line_finish_utf8(result);
                if (this._in !== stream)
                    return;
                this._requested = null;
                if (line === null || line === 'Q') {
                    this._stop(true);
                    return;
                }
                this._reply(line);
            } catch (e) {
                if (this._in === stream)
                    this._fail(e);
            }
        });
    }

    _reply(line) {
        if (line === 'H' || this._locked() || this._command === 3) {
            this._hide();
            return;
        }
        if (line === 'K')
            return;
        const parts = line.split(' ');
        if (parts.length !== 7 || (parts[0] !== 'F' && parts[0] !== 'P'))
            throw new Error('Unexpected Mochi renderer message');
        this._private = parts[0] === 'P';
        if (this._capturing()) {
            this._hide();
            return;
        }
        const [x, y, w, h, pointer] = parts.slice(1, 6).map(Number);
        if (![x, y, w, h, pointer].every(Number.isSafeInteger) ||
            w < 1 || h < 1 || w > 2048 || h > 2048 || w * h > 1048576 ||
            Math.abs(x) > 131072 || Math.abs(y) > 131072 || pointer < 0 || pointer > 2 ||
            parts[6].length !== 4 * Math.ceil(w * h * 4 / 3))
            throw new Error('Invalid Mochi frame header');
        const pixels = GLib.base64_decode(parts[6]);
        if (pixels.length !== w * h * 4)
            throw new Error('Truncated Mochi frame');
        this._image.set_bytes(new GLib.Bytes(pixels), Cogl.PixelFormat.BGRA_8888_PRE, w, h, w * 4);
        this._actor.set_position(x, y);
        this._actor.set_size(w, h);
        if (Main.uiGroup.get_last_child() !== this._actor)
            Main.uiGroup.set_child_above_sibling(this._actor, null);
        this._actor.show();
        if (pointer && !this._hidden && this._tracker.get_pointer_visible()) {
            this._hidden = true;
            this._tracker.set_pointer_visible(false);
        } else if (!pointer) {
            this._restore();
        }
    }

    _restore() {
        if (this._hidden) {
            this._hidden = false;
            this._tracker.set_pointer_visible(true);
        }
    }

    _hide() {
        this._restore();
        this._actor?.hide();
    }

    _fail(e) {
        this._stop(true);
        logError(e, 'Mochi & the Dot');
        Main.notifyError('糯米貓無法連線', '請重新執行 Mochi Cursor 或檢查執行檔位置。');
    }

    _forget() {
        if (this._active?.query_exists(null)) {
            try { this._active.delete(null); } catch (e) { logError(e); }
        }
    }

    _disconnect(start) {
        for (const [object, id] of this._signals.splice(start))
            object.disconnect(id);
    }

    _stop(forget) {
        this._hide();
        this._private = false;
        if (forget)
            this._forget();
        if (!this._child)
            return;
        if (this._clock)
            GLib.source_remove(this._clock);
        this._clock = 0;
        this._dropSink();
        if (this._key) {
            global.display.ungrab_accelerator(this._key);
            this._key = 0;
        }
        this._disconnect(this._runningSignals);
        const pipe = this._out;
        this._in = this._out = this._child = null;
        // Closing stdin signals the renderer to exit and save settings.
        try { pipe?.close(null); } catch (e) { logError(e); }
    }

    disable() {
        if (!this._actor)
            return;
        this._stop(false);
        this._disconnect(0);
        if (this._launchTimer)
            GLib.source_remove(this._launchTimer);
        this._launchTimer = 0;
        this._watch.cancel();
        if (this._ourOpen && Main.screenshotUI?.open === this._ourOpen)
            Main.screenshotUI.open = this._oldOpen;
        this._ourOpen = this._oldOpen = null;
        for (const [handle, id] of this._recorders)
            handle.disconnect(id);
        this._recorders.clear();
        this._button.destroy();
        this._actor.destroy();
        this._actor = this._button = this._image = this._tracker = this._watch = null;
    }
}
