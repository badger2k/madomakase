// madomakase: how much goes through the network now, YASB's own widget. Click: popup with the use per day; right-click: the
// amounts since the bar was started. It reads Windows' own counters, once for all monitors, and asks nothing on the internet.
// Download above upload in small type, so that it takes little room; on a low bar next to each other.
// Every option: yasbc addons install NetworkTraffic (writes them to widgets\NetworkTraffic in YASB's config folder).
import QtQuick
import Yasb.Widgets

NetworkTraffic {
    id: traffic

    readonly property bool low: bar.height < 26

    settings {
        popupTitleFont.pixelSize: 14
        icon: ""
        label: "{download_speed}\u2193" + (traffic.low ? " " : "\n") + "{upload_speed}\u2191"
        alternateLabel: "{session_downloaded}\u2193" + (traffic.low ? " " : "\n") + "{session_uploaded}\u2191"
        updateInterval: 2000
        labelAlignment: Qt.AlignRight
        labelWidth: traffic.showAlternate ? 0 : Math.ceil(most.advanceWidth)
        font.pixelSize: traffic.low ? traffic.theme.bar.font.pixelSize : 10
    }

    // The widest it gets: in a font like Segoe UI an M is wider than a K, and the widgets next to it would move with every number
    TextMetrics {
        id: most
        font.family: traffic.theme.bar.font.family
        font.weight: traffic.theme.bar.font.weight
        font.pixelSize: traffic.settings.font.pixelSize
        text: "999M\u2193" + (traffic.low ? " 999M\u2191" : "")
    }

    // Numbers as in Windows' region, and short. On the bar (there with a threshold) only the letter of the unit, bits per
    // second as in the popup, and always four characters wide, so that the widgets next to it stay where they are.
    function speed(bytesPerSecond: real, threshold: real): string {
        const units = ["bps", "Kbps", "Mbps", "Gbps", "Tbps"]
        let value = bytesPerSecond < threshold ? 0 : Math.max(0, bytesPerSecond) * 8
        let unit = value === 0 ? 1 : 0
        while (value >= 999.5 && unit < units.length - 1) {
            value /= 1000
            ++unit
        }
        const text = value.toLocaleString(Qt.locale(), "f", unit > 1 && value < 9.95 ? 1 : 0)
        return threshold > 0 ? (text + units[unit][0]).padStart(4, "\u00a0") : text + "\u00a0" + units[unit]
    }

    function dataSize(bytes: real): string {
        const units = ["B", "KB", "MB", "GB", "TB", "PB"]
        let value = Math.max(0, bytes)
        let unit = 0
        while (value >= 1000 && unit < units.length - 1) {
            value /= 1000
            ++unit
        }
        return value.toLocaleString(Qt.locale(), "f", unit === 0 ? 0 : 1) + "\u00a0" + units[unit]
    }
}
