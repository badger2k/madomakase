// winomarchy: Wi-Fi / Ethernet, YASB's own widget. Click: popup with the Wi-Fi networks and, where WireGuard is installed,
// its tunnels. YASB's popup has no place for more, so that section is put into it here, above the links at the bottom; if
// YASB builds the popup differently one day, the section is missing and the rest works. OmarchyHelper does the work (Vpn.cs).
// Every option: yasbc addons install Network (writes them to widgets\Network in YASB's config folder).
import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Widgets

Network {
    id: net

    settings {
        wifiIcons: ["\uDB82\uDD1F", "\uDB82\uDD22", "\uDB82\uDD25", "\uDB82\uDD28"]
        ethernetIcon: "\uDB80\uDE00"
        disconnectedIcon: "\uDB82\uDD2E"
    }

    readonly property string helperFolder: Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\"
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
        vpnHelper.command = [helperFolder + "OmarchyHelper.exe", "--vpn", what]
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
                        text: tunnel.changing ? (tunnel.on ? "Connecting..." : "Disconnecting...") : tunnel.on ? "Connected" : ""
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
                    : !net.vpn.ready ? "Switching tunnels needs admin rights. Allow it once for this bar; any program you run can then switch them too."
                    : net.vpn.tunnels.length === 0 ? "No tunnels yet. Add them in WireGuard." : ""
                textFormat: Text.PlainText
                wrapMode: Text.WordWrap
                color: net.vpn.error !== "" && net.pending === "" ? net.settings.errorColor : net.settings.popupSecondaryTextColor
                font: net.settings.popupSmallFont
            }

            Button {
                Layout.leftMargin: 18
                Layout.bottomMargin: 8
                visible: !net.vpn.ready
                enabled: net.pending === ""
                text: net.pending === "setup" ? "Waiting..." : "Allow"
                onClicked: net.changeVpn("setup", true)
            }
        }
    }
}
