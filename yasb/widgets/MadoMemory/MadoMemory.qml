// madomakase: memory usage, YASB's own widget. Click: popup with a graph and details.
// Every option: yasbc addons install Memory (writes them to widgets\Memory in YASB's config folder).
import Yasb.Widgets
import "../MadoIcon"

Memory {
    id: shown

    settings {
        popupTitleFont.pixelSize: 14
        icon: "\uDB80\uDF5B"
    }

    MadoBeside { widget: shown }
}
