// winomarchy: Wi-Fi / Ethernet, YASB's own widget. Click: popup with the Wi-Fi networks.
// Every option: yasbc addons install Network (writes them to widgets\Network in YASB's config folder).
import Yasb.Widgets

Network {
    settings {
        wifiIcons: ["\uDB82\uDD1F", "\uDB82\uDD22", "\uDB82\uDD25", "\uDB82\uDD28"]
        ethernetIcon: "\uDB80\uDE00"
        disconnectedIcon: "\uDB82\uDD2E"
    }
}
