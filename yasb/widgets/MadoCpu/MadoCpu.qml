// madomakase: CPU needle gauge. The numbers and the popup (click: graph and details) are YASB's own CPU widget's,
// which lies over the gauge unseen and takes the clicks.
import QtQuick
import QtQuick.Controls
import QtQuick.Shapes
import Yasb
import Yasb.Bar
import Yasb.Widgets

Item {
    id: root

    required property BarBase bar
    readonly property var colors: bar.theme.colors
    readonly property real load: Math.max(0, Math.min(100, monitor.data.percent.total))
    readonly property color hot: load >= 90 ? colors.critical : colors.text

    implicitWidth: row.implicitWidth
    implicitHeight: row.implicitHeight

    CpuMonitor {
        id: monitor

        updateInterval: 2000
    }

    Row {
        id: row

        anchors.verticalCenter: parent.verticalCenter
        spacing: Math.round(5 * Screen.devicePixelRatio) / Screen.devicePixelRatio        // as MadoIcon's gap

        // arc from 7 to 5 o'clock, bright up to the load, needle on the load
        Shape {
            id: gauge

            readonly property real size: root.bar.theme.bar.iconFont.pixelSize
            readonly property real centreX: size / 2
            readonly property real centreY: size * 0.56
            readonly property real r: size * 0.44
            readonly property real angle: 135 + 270 * root.load / 100
            readonly property real radians: angle * Math.PI / 180

            anchors.verticalCenter: parent.verticalCenter
            width: size
            height: size
            preferredRendererType: Shape.CurveRenderer

            ShapePath {
                strokeColor: root.colors.textTertiary
                strokeWidth: gauge.size * 0.12
                fillColor: "transparent"
                capStyle: ShapePath.FlatCap
                PathAngleArc { centerX: gauge.centreX; centerY: gauge.centreY; radiusX: gauge.r; radiusY: gauge.r; startAngle: 135; sweepAngle: 270 }
            }
            ShapePath {
                strokeColor: root.hot
                strokeWidth: gauge.size * 0.12
                fillColor: "transparent"
                capStyle: ShapePath.FlatCap
                PathAngleArc { centerX: gauge.centreX; centerY: gauge.centreY; radiusX: gauge.r; radiusY: gauge.r; startAngle: 135; sweepAngle: 270 * root.load / 100 }
            }
            ShapePath {
                strokeColor: root.hot
                strokeWidth: gauge.size * 0.1
                fillColor: "transparent"
                capStyle: ShapePath.RoundCap
                startX: gauge.centreX
                startY: gauge.centreY
                PathLine { x: gauge.centreX + gauge.r * 0.7 * Math.cos(gauge.radians); y: gauge.centreY + gauge.r * 0.7 * Math.sin(gauge.radians) }
            }
            ShapePath {
                strokeWidth: 0
                strokeColor: "transparent"
                fillColor: root.hot
                PathAngleArc { centerX: gauge.centreX; centerY: gauge.centreY; radiusX: gauge.size * 0.11; radiusY: gauge.size * 0.11; startAngle: 0; sweepAngle: 360 }
            }
        }

        Label {
            anchors.verticalCenter: parent.verticalCenter
            text: root.load.toFixed(0) + "%"
            color: root.hot
        }
    }

    Cpu {
        anchors.fill: parent
        bar: root.bar
        opacity: 0
        settings.popupTitleFont.pixelSize: 14
    }
}
