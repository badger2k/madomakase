// madomakase: Bluetooth, YASB's own widget. Click: popup with the switch and the paired devices; the tooltip lists the connected ones.
// Every option: yasbc addons install Bluetooth (writes them to widgets\Bluetooth in YASB's config folder).
import Yasb.Widgets
import "../MadoIcon"

Bluetooth {
    id: shown

    settings {
        popupTitleFont.pixelSize: 14
        offIcon: "\uDB80\uDCB2"
        onIcon: "\uDB80\uDCAF"
        connectedIcon: "\uDB80\uDCB1"
        offColor: theme.colors.textTertiary
        connectedColor: theme.colors.text
    }

    MadoBeside { widget: shown }
}
