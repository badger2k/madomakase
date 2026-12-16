// winomarchy: sound, YASB's own widget. Click: popup with devices and app volumes, scroll: volume.
// Every option: yasbc addons install Volume (writes them to widgets\Volume in YASB's config folder).
import Yasb.Widgets

Volume {
    settings {
        icons: ["\uDB81\uDD7F", "\uDB81\uDD7F", "\uDB81\uDD80", "\uDB81\uDD7E"]
        mutedIcon: "\uDB81\uDD81"
        label: "{level}"
    }
}
