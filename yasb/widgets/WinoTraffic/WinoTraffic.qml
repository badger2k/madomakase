// winomarchy: how much goes through the network now, YASB's own widget. Click: popup with the use per day; right-click: the
// amounts since the bar was started. It reads Windows' own counters, once for all monitors, and asks nothing on the internet.
// Every option: yasbc addons install NetworkTraffic (writes them to widgets\NetworkTraffic in YASB's config folder).
import QtQuick
import Yasb.Widgets

NetworkTraffic {
    settings {
        icon: ""
        label: "{download_speed}\u2193 {upload_speed}\u2191"
        alternateLabel: "{session_downloaded}\u2193 {session_uploaded}\u2191"
        updateInterval: 2000
    }

    // Numbers as in Windows' region, and short. On the bar (there with a threshold) always eight characters wide, so that the
    // widgets next to it stay where they are.
    function speed(bytesPerSecond: real, threshold: real): string {
        const units = ["bps", "Kbps", "Mbps", "Gbps", "Tbps"]
        let value = bytesPerSecond < threshold ? 0 : Math.max(0, bytesPerSecond) * 8
        let unit = value === 0 ? 1 : 0
        while (value >= 1000 && unit < units.length - 1) {
            value /= 1000
            ++unit
        }
        const text = value.toLocaleString(Qt.locale(), "f", unit > 1 && value < 9.95 ? 1 : 0) + "\u00a0" + units[unit]
        return threshold > 0 ? text.padStart(8, "\u00a0") : text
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
