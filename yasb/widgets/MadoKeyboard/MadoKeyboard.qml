// madomakase: keyboard layout, YASB's own widget. Click: popup with the installed layouts.
// Every option: yasbc addons install Language (writes them to widgets\Language in YASB's config folder).
import Yasb.Widgets
import "../MadoIcon"

Language {
    id: shown

    settings {
        icon: "\uDB80\uDF0C"
        label: "{lang[language_code]}"
        updateInterval: 3000
    }

    MadoBeside { widget: shown }
}
