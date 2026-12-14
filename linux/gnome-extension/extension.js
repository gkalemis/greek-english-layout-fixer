import Gio from 'gi://Gio';
import Shell from 'gi://Shell';
import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';
import {getInputSourceManager} from 'resource:///org/gnome/shell/ui/status/keyboard.js';

const NAME = 'org.gkalemis.LayoutFix.Gnome';
const PATH = '/org/gkalemis/LayoutFix/Gnome';
const SOURCES = new Set(['layoutfix-en', 'layoutfix-el']);
const INTERFACE = `<node><interface name="${NAME}">
  <method name="GetContext">
    <arg type="s" direction="out" name="window"/>
    <arg type="s" direction="out" name="application"/>
    <arg type="s" direction="out" name="source"/>
  </method>
  <method name="Switch">
    <arg type="s" direction="in" name="window"/>
    <arg type="s" direction="in" name="expectedSource"/>
    <arg type="s" direction="in" name="targetSource"/>
    <arg type="b" direction="out" name="switched"/>
  </method>
</interface></node>`;

export default class LayoutFixExtension extends Extension {
    enable() {
        this._tracker = Shell.WindowTracker.get_default();
        this._input = getInputSourceManager();
        this._service = Gio.DBusExportedObject.wrapJSObject(INTERFACE, this);
        this._service.export(Gio.DBus.session, PATH);
        this._owner = Gio.bus_own_name_on_connection(
            Gio.DBus.session, NAME, Gio.BusNameOwnerFlags.NONE, null, null);
    }

    disable() {
        Gio.bus_unown_name(this._owner);
        this._service.unexport();
        this._service = null;
        this._input = null;
        this._tracker = null;
    }

    GetContext() {
        const window = global.display.focus_window;
        const app = window ? this._tracker.get_window_app(window) : null;
        const source = this._input.currentSource;
        return [window ? String(window.get_stable_sequence()) : '',
            app?.get_app_info()?.get_id() ?? '', source?.type === 'ibus' ? source.id : ''];
    }

    Switch(window, expectedSource, targetSource) {
        const [focused, , current] = this.GetContext();
        if (!focused || focused !== window || current !== expectedSource ||
            !SOURCES.has(current) || !SOURCES.has(targetSource) || current === targetSource)
            return false;

        const target = Object.values(this._input.inputSources)
            .find(source => source.type === 'ibus' && source.id === targetSource);
        if (!target)
            return false;

        target.activate(false);
        return true;
    }
}
