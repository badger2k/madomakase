// winomarchy: sound, YASB's own widget. Click: popup with devices and app volumes, scroll: volume.
// Below them the microphone: which one, its level, on / off. YASB's popup has no place for more, so that section is put into
// it here, above the link at the bottom; if YASB builds the popup differently one day, it is missing and the rest works.
// Windows tells YASB about every change of the microphone: nothing is looked up again and again, and nothing is recorded.
// Every option: yasbc addons install Volume (writes them to widgets\Volume in YASB's config folder).
import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Widgets

Volume {
    id: sound

    settings {
        icons: ["\uDB81\uDD7F", "\uDB81\uDD7F", "\uDB81\uDD80", "\uDB81\uDD7E"]
        mutedIcon: "\uDB81\uDD81"
        label: "{level}"
    }

    // winomarchy's words in the language chosen (Lang.cs); empty: English
    readonly property var words: {
        try {
            const path = Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\words.json"
            return FileStore.exists(path) ? JSON.parse(FileStore.read(path)) : {}
        } catch (e) {
            return {}
        }
    }
    function t(s: string): string { return words[s] ?? s }

    property QtObject soundPopup: null

    Component.onCompleted: {
        for (const item of sound.data) {
            if (item && item.title === "Volume" && item.devicesOpen !== undefined)
                soundPopup = item
        }
        const column = soundPopup?.content?.[0]?.children?.[0]
        const footer = column ? Array.from(column.children).find(item => item.Accessible.role === Accessible.Link) : null
        if (!footer)
            return
        if (!microphone.createObject(column)) {
            console.warn("WinoSound.qml:0 Error: " + microphone.errorString())       // Settings > Health finds it
            return
        }
        footer.parent = null            // and to the end again, below the section
        footer.parent = column
    }

    AudioInput { id: mic }

    // as YASB's own buttons in this popup, which cannot be used from another file
    component IconKey: Item {
        id: key

        property string glyph
        property int iconSize: 14
        property font iconFont
        property bool checked: false
        property string tip

        signal clicked

        implicitWidth: iconSize + 12
        implicitHeight: iconSize + 12
        Accessible.role: Accessible.Button
        Accessible.name: tip
        Accessible.onPressAction: clicked()
        ToolTip.visible: keyArea.containsMouse && tip !== ""
        ToolTip.delay: 500
        ToolTip.text: tip

        Rectangle {
            anchors.fill: parent
            radius: 4
            color: keyArea.containsMouse ? sound.settings.popupHoverColor : key.checked ? sound.settings.popupSelectedColor : "transparent"
        }
        Text {
            anchors.centerIn: parent
            text: key.glyph
            color: sound.settings.popupTextColor
            opacity: key.checked || keyArea.containsMouse ? 1 : 0.6
            font.family: key.iconFont.family
            font.weight: key.iconFont.weight
            font.variableAxes: key.iconFont.variableAxes
            font.pixelSize: key.iconSize
        }
        MouseArea {
            id: keyArea
            anchors.fill: parent
            hoverEnabled: true
            onClicked: key.clicked()
        }
    }

    Component {
        id: microphone

        ColumnLayout {
            id: section

            property bool devicesOpen: false

            Layout.fillWidth: true
            spacing: 0

            Connections {
                target: sound.soundPopup
                function onVisibleChanged() { section.devicesOpen = false }
            }

            Rectangle {
                Layout.fillWidth: true
                implicitHeight: 1
                color: sound.settings.popupDividerColor
            }

            RowLayout {
                Layout.fillWidth: true
                Layout.leftMargin: 16
                Layout.rightMargin: 10
                Layout.topMargin: 10
                Layout.bottomMargin: 4
                spacing: 2

                Text {
                    Layout.fillWidth: true
                    text: mic.available ? mic.deviceName : sound.t("No microphone")
                    textFormat: Text.PlainText
                    elide: Text.ElideRight
                    color: mic.available ? sound.settings.popupTextColor : sound.settings.popupSecondaryTextColor
                    font: sound.settings.popupFont
                }
                IconKey {
                    visible: mic.devices.length > 1
                    glyph: section.devicesOpen ? sound.settings.popupIcons.collapse : sound.settings.popupIcons.expand
                    iconFont: sound.settings.popupIconFont
                    iconSize: 12
                    checked: section.devicesOpen
                    tip: sound.t("Microphones")
                    onClicked: section.devicesOpen = !section.devicesOpen
                }
            }

            Repeater {
                model: section.devicesOpen ? mic.devices : []

                delegate: Rectangle {
                    id: device

                    required property var modelData

                    function choose(): void {
                        mic.setDevice(modelData.id)
                        section.devicesOpen = false
                    }

                    Layout.fillWidth: true
                    Layout.leftMargin: 8
                    Layout.rightMargin: 8
                    implicitHeight: 34
                    radius: 4
                    color: modelData.current ? sound.settings.popupSelectedColor : area.containsMouse ? sound.settings.popupHoverColor : "transparent"
                    Accessible.role: Accessible.RadioButton
                    Accessible.name: modelData.name
                    Accessible.checked: modelData.current
                    Accessible.onPressAction: choose()

                    Text {
                        x: 10
                        width: parent.width - 46
                        anchors.verticalCenter: parent.verticalCenter
                        text: device.modelData.name
                        textFormat: Text.PlainText
                        elide: Text.ElideRight
                        color: device.modelData.current ? sound.settings.popupTextColor : sound.settings.popupSecondaryTextColor
                        font: sound.settings.popupFont
                    }
                    Text {
                        anchors.right: parent.right
                        anchors.rightMargin: 10
                        anchors.verticalCenter: parent.verticalCenter
                        visible: device.modelData.current
                        text: sound.settings.popupIcons.check
                        color: sound.settings.accentColor
                        font.family: sound.settings.popupIconFont.family
                        font.pixelSize: sound.settings.checkIconSize
                    }
                    MouseArea {
                        id: area
                        anchors.fill: parent
                        hoverEnabled: true
                        cursorShape: Qt.PointingHandCursor
                        onClicked: device.choose()
                    }
                }
            }

            RowLayout {
                Layout.fillWidth: true
                Layout.leftMargin: 10
                Layout.rightMargin: 12
                Layout.bottomMargin: 10
                visible: mic.available
                spacing: 4

                IconKey {
                    glyph: mic.muted ? "\uDB80\uDF6D" : "\uDB80\uDF6C"
                    iconFont: sound.settings.iconFont
                    iconSize: 16
                    tip: mic.muted ? sound.t("Switch the microphone on") : sound.t("Switch the microphone off")
                    onClicked: mic.toggleMute()
                }
                Slider {
                    Layout.fillWidth: true
                    from: 0
                    to: 100
                    value: mic.volume
                    enabled: !mic.muted             // moving it would switch the microphone on
                    onMoved: mic.setVolume(Math.round(value))
                    Accessible.name: sound.t("Microphone")
                }
                Text {
                    Layout.preferredWidth: 28
                    horizontalAlignment: Text.AlignRight
                    text: mic.volume
                    color: sound.settings.popupTextColor
                    font: sound.settings.popupFont
                }
                Switch {
                    checkable: false
                    checked: !mic.muted
                    onClicked: mic.toggleMute()
                    Accessible.name: sound.t("Microphone")
                }
            }
        }
    }
}
