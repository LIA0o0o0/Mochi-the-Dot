
// Exercise real GLib I/O without installing an extension into a user session.
const {GLib, Gio} = imports.gi;
const loop = new GLib.MainLoop(null, false);
const signal = () => ({connect() { return 1; }, disconnect() {}});
let visible = true;
const tracker = {...signal(), get_pointer_visible() { return visible; },
    set_pointer_visible(v) { visible = v; }};
const global = {
    backend: {get_cursor_tracker: () => tracker},
    get_pointer: () => [12, 34, 5], stage: signal(),
    display: {grab_accelerator: () => 0},
};
const Meta = {is_wayland_compositor: () => true, KeyBindingFlags: {NONE: 0}};
const Volume = {};
const Clutter = {
    ActorAlign: {CENTER: 0},
    Actor: class {set_position() {} set_size() {} show() {} hide() {} destroy() {}},
    Image: class {set_bytes(bytes) { check(bytes.get_size() === 4); }},
    ModifierType: {BUTTON1_MASK: 1, BUTTON2_MASK: 2, BUTTON3_MASK: 4},
};
const PanelMenu = {Button: class {
    constructor() {this.menu = {addAction() {}};}
    add_child() {}
    destroy() {}
}};
const St = {Label: class {}};
const Cogl = {PixelFormat: {BGRA_8888_PRE: 1}};
const Main = {
    panel: {addToStatusArea() {}},
    sessionMode: signal(),
    uiGroup: {add_child() {}, get_last_child() {}, set_child_above_sibling() {}},
    layoutManager: {monitors: [{x: -50, y: 0, width: 800, height: 600}]},
    screenshotUI: {open() { check(visible); }},
    notifyError() { check(false); },
};
let failed = false;
function check(ok) {
    if (!ok) {
        failed = true;
        loop.quit();
    }
}
const bridge = new MochiBridge();
let frames = 0;
const originalOpen = Main.screenshotUI.open;
const reply = bridge._reply.bind(bridge);
bridge._reply = function (line) {
    reply(line);
    frames++;
    check(visible === [false, false, true, true, false, false][frames - 1]);
    if (frames === 2) {
        Main.screenshotUI.open();
        check(visible);
    }
};
bridge.enable();
GLib.timeout_add(GLib.PRIORITY_DEFAULT, 35, () => {
    if (bridge._child)
        return GLib.SOURCE_CONTINUE;
    check(visible && frames === 6 && !bridge._active.query_exists(null));
    bridge.disable();
    check(Main.screenshotUI.open === originalOpen);
    loop.quit();
    return GLib.SOURCE_REMOVE;
});
GLib.timeout_add(GLib.PRIORITY_DEFAULT, 5000, () => {
    check(false);
    return GLib.SOURCE_REMOVE;
});
loop.run();
if (failed)
    throw new Error('GNOME bridge test failed on reply ' + frames);
print('PASS GNOME bridge subprocess, pointer state, screenshot and exit');
