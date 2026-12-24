// madomakase: Wi-Fi / Ethernet, YASB's own widget. Click: popup with the Wi-Fi networks and, where WireGuard is installed,
// its tunnels. YASB's popup has no place for more, so that section is put into it here, above the links at the bottom; if
// YASB builds the popup differently one day, the section is missing and the rest works. MadomakaseHelper does the work (Vpn.cs).
// On the bar a VPN gets an icon of its own next to the usual one, which keeps showing Wi-Fi's signal or Ethernet.
// Every option: yasbc addons install Network (writes them to widgets\Network in YASB's config folder).
import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Widgets
import "../MadoButton"

Network {
    id: net

    settings {
        popupTitleFont.pixelSize: 14
        wifiIcons: ["\uDB82\uDD1F", "\uDB82\uDD22", "\uDB82\uDD25", "\uDB82\uDD28"]
        ethernetIcon: "\uDB80\uDE00"
        disconnectedIcon: "\uDB82\uDD2E"
        otherIcon: net.vpnGlyph
    }

    // madomakase's words in the language chosen (Lang.cs); empty: English
    readonly property var words: {
        try {
            const path = Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\words.json"
            return FileStore.exists(path) ? JSON.parse(FileStore.read(path)) : {}
        } catch (e) {
            return {}
        }
    }
    function t(s: string): string {
        const bare = s.trim()
        return words[bare] ? s.replace(bare, () => words[bare]) : s
    }

    readonly property string vpnGlyph: "\uDB82\uDD9D"
    // from the helper: is a VPN on, and what it goes through
    property var network: ({ vpn: false })
    readonly property bool vpnFirst: primary.kind === "other"          // Windows reports the VPN as the connection
    readonly property var below: vpnFirst && (network.kind === "wifi" || network.kind === "ethernet") ? network : null

    function readNetwork(): void {
        const path = helperFolder + "network.json"
        try {
            const text = FileStore.exists(path) ? FileStore.read(path) : ""
            if (text !== "" && text !== JSON.stringify(network))
                network = JSON.parse(text)
        } catch (e) {
            // half written: next time
        }
    }

    // YASB's own icon, with what is below the VPN; and the VPN's next to it
    function setUpIcons(): void {
        for (const row of net.children) {
            const icon = Array.from(row.children).find(item => item.objectName === "icon" && item.strength !== undefined)
            if (!icon)
                continue
            icon.icons = Qt.binding(() => net.below ? net.settings.wifiIcons : net.signalIcons)
            icon.strength = Qt.binding(() => net.below ? net.below.signal : net.primary.signal ?? -1)
            icon.glyph = Qt.binding(() => net.below ? (net.below.kind === "ethernet" ? net.settings.ethernetIcon : "") : net.connectionIcon)
            vpnIcon.createObject(row)
            return
        }
    }

    readonly property string helperFolder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    property QtObject networkPopup: null
    readonly property bool popupOpen: networkPopup !== null && networkPopup.visible
    property var vpn: ({ installed: false, ready: false, error: "", tunnels: [] })
    // the tunnel being switched, or "setup"; shown as it will be until the helper is done
    property string pending: ""
    property bool pendingOn: false
    property string lastAnswer: ""

    function readVpn(): void {
        const path = helperFolder + "vpn.json"
        try {
            if (FileStore.exists(path))
                vpn = JSON.parse(FileStore.read(path))
        } catch (e) {
            // half written: next time
        }
    }

    function runVpn(what: string): void {
        vpnHelper.command = [helperFolder + "MadomakaseHelper.exe", "--vpn", what]
        vpnHelper.run()
    }

    function changeVpn(name: string, on: bool): void {
        if (pending !== "")
            return
        pending = name
        pendingOn = on
        lastAnswer = vpn.at ?? ""
        patience.restart()
        runVpn(name === "setup" ? "setup" : (on ? "on:" : "off:") + name)
    }

    function settle(): void {
        if (pending === "" || vpn.at === lastAnswer)
            return
        const tunnel = vpn.tunnels.find(t => t.name === pending)
        if (vpn.error !== "" || (pending === "setup" ? vpn.ready : tunnel !== undefined && tunnel.on === pendingOn))
            pending = ""
    }

    onPopupOpenChanged: {
        if (popupOpen && pending === "")
            runVpn("list")
    }

    Component.onCompleted: {
        setUpIcons()
        for (const item of net.data) {
            if (item && item.objectName === "popup")
                networkPopup = item
        }
        const surface = networkPopup?.content?.[0]
        const column = surface?.children?.[0]
        if (!column)
            return
        const footer = Array.from(column.children).find(item => item.showsError !== undefined)
        if (!footer)
            return
        vpnSection.createObject(column)
        footer.parent = null            // and to the end again, below the section
        footer.parent = column
    }

    Process {
        id: vpnHelper
    }

    Timer {
        interval: net.popupOpen || net.pending !== "" ? 1000 : 5000
        repeat: true
        running: true
        triggeredOnStart: true
        onTriggered: net.readNetwork()
    }

    Component {
        id: vpnIcon

        // the same box as YASB's icon, so that both are at the same height
        Item {
            y: Math.round(((parent?.height ?? 0) - height) / 2)
            width: net.settings.iconSize
            height: net.settings.iconSize
            visible: net.network.vpn && (!net.vpnFirst || net.below !== null)

            Text {
                anchors.fill: parent
                horizontalAlignment: Text.AlignHCenter
                verticalAlignment: Text.AlignVCenter
                text: net.vpnGlyph
                color: net.settings.textColor
                font.family: net.settings.iconFont.family
                font.weight: net.settings.iconFont.weight
                font.pixelSize: net.settings.iconSize
            }
        }
    }

    Timer {
        interval: 300
        repeat: true
        running: net.popupOpen
        triggeredOnStart: true
        onTriggered: {
            net.readVpn()
            net.settle()
        }
    }

    // switched elsewhere, in WireGuard's own window, while the popup is open
    Timer {
        interval: 3000
        repeat: true
        running: net.popupOpen && net.pending === "" && net.vpn.installed
        onTriggered: net.runVpn("state")
    }

    Timer {
        id: patience

        interval: 65000
        onTriggered: net.pending = ""
    }

    Component {
        id: vpnSection

        ColumnLayout {
            id: section

            Layout.fillWidth: true
            visible: net.vpn.installed
            spacing: 0

            Rectangle {
                Layout.fillWidth: true
                Layout.topMargin: 8
                Layout.leftMargin: 16
                Layout.rightMargin: 16
                implicitHeight: 1
                color: net.settings.popupDividerColor
            }

            Label {
                Layout.leftMargin: 18
                Layout.topMargin: 12
                Layout.bottomMargin: 4
                text: "WireGuard"
                color: net.settings.popupTextColor
                font: net.settings.popupStrongFont
            }

            Repeater {
                model: net.vpn.ready ? net.vpn.tunnels : []

                delegate: RowLayout {
                    id: tunnel

                    required property var modelData
                    readonly property bool changing: net.pending === modelData.name
                    readonly property bool on: changing ? net.pendingOn : modelData.on

                    Layout.fillWidth: true
                    Layout.leftMargin: 18
                    Layout.rightMargin: 12
                    Layout.preferredHeight: 36

                    Label {
                        Layout.fillWidth: true
                        text: tunnel.modelData.name
                        textFormat: Text.PlainText
                        elide: Text.ElideRight
                        color: net.settings.popupTextColor
                    }
                    Label {
                        text: tunnel.changing ? (tunnel.on ? net.t("Connecting...") : net.t("Disconnecting...")) : tunnel.on ? net.t("Connected") : ""
                        color: net.settings.popupSecondaryTextColor
                        font: net.settings.popupSmallFont
                    }
                    Switch {
                        checkable: false
                        checked: tunnel.on
                        enabled: net.pending === ""
                        Accessible.name: "WireGuard " + tunnel.modelData.name
                        onClicked: net.changeVpn(tunnel.modelData.name, !tunnel.on)
                    }
                }
            }

            Label {
                Layout.fillWidth: true
                Layout.leftMargin: 18
                Layout.rightMargin: 18
                Layout.bottomMargin: 6
                visible: text !== ""
                text: net.vpn.error !== "" && net.pending === "" ? net.vpn.error
                    : !net.vpn.ready ? net.t("Switching tunnels needs admin rights. Allow it once for this bar; any program you run can then switch them too.")
                    : net.vpn.tunnels.length === 0 ? net.t("No tunnels yet. Add them in WireGuard.") : ""
                textFormat: Text.PlainText
                wrapMode: Text.WordWrap
                color: net.vpn.error !== "" && net.pending === "" ? net.settings.errorColor : net.settings.popupSecondaryTextColor
                font: net.settings.popupSmallFont
            }

            MadoButton {
                theme: net.theme
                Layout.leftMargin: 18
                Layout.bottomMargin: 8
                visible: !net.vpn.ready
                enabled: net.pending === ""
                text: net.pending === "setup" ? net.t("Waiting...") : net.t("Allow")
                onClicked: net.changeVpn("setup", true)
            }
        }
    }
}
