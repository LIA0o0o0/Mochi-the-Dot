
export default class MochiExtension extends Extension {
    enable() {
        this._bridge = new MochiBridge();
        this._bridge.enable();
    }

    disable() {
        this._bridge?.disable();
        this._bridge = null;
    }
}
