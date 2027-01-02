// madomakase: a symbol on the bar, as large as all the others and exactly in the middle. Not a widget: a part for them.
//
//   import "../MadoIcon"
//   MadoIcon { bar: root.bar; glyph: "\uF0F3"; color: root.colors.text; anchors.verticalCenter: parent.verticalCenter }
//
// With a number beside it: tight, in a Row with "spacing: icon.gap" (MadoBeside.qml does that for YASB's own widgets).
//
// The symbols of a Nerd Font are not equally large and not in the middle of their boxes, and as small text Windows moves each to
// whole pixels in its own way. So this one is measured and drawn as a shape: its longer side is 6/7 of the bar's icon size, and
// its middle is the middle of the box, at every resolution and scaling. All icons take the same room, whatever they show.
import QtQuick
import QtQuick.Shapes
import Yasb.Bar

Item {
    id: root

    required property BarBase bar
    property string glyph: ""
    property color color: bar.theme.colors.text
    // for a sign that looks larger (a solid one) or smaller than the others, although it is not
    property real optical: 1
    // for a sign with thinner lines than the others: so many pixels more on every side
    property real thicker: 0
    // no room at its left and right: with a text beside it, or a narrow sign would stand further away from it than a wide one
    property bool tight: false
    // a sign that is one of several steps (the waves of the speaker): the largest of them, so that all are drawn in its size and place
    property string largest: ""

    readonly property int size: Math.ceil(bar.theme.bar.iconFont.pixelSize)
    readonly property real dpr: Screen.devicePixelRatio || 1
    // from the sign to the text beside it: the same for all
    readonly property real gap: Math.round(5 * dpr) / dpr
    // the ink at 200 pixels
    readonly property rect own: metrics.tightBoundingRect
    readonly property rect ink: largest !== "" ? most.tightBoundingRect : own
    // the longer side in whole pixels of the monitor, so that its edges are sharp
    readonly property real side: Math.max(1, Math.round(size * 6 / 7 * optical * dpr) / dpr - 2 * thicker)
    readonly property real k: side / Math.max(1, ink.width, ink.height)

    implicitWidth: tight ? Math.ceil(ink.width * k * dpr - 0.01) / dpr : size
    // as odd or even as the bar's height, or the middle would lie between two pixels
    implicitHeight: size + (Math.round(bar.height) + size) % 2
    width: implicitWidth
    height: implicitHeight

    // At 125 % or 150 % a widget can begin between two pixels: what is drawn goes to the next whole one. The bar counts "moved" when that may have
    // changed (MadoSharp.qml)
    readonly property int moved: bar.moved ?? 0
    readonly property point start: Qt.point(tight ? 0 : (width - side) / 2, (height - side) / 2)
    property point at: start
    // a little less than half goes down: where it is exactly between two, all go the same way
    function whole(p: real): real { return Math.round(p * dpr - 0.02) / dpr - p }
    function settle(): void {
        const p = mapToItem(null, start.x, start.y)
        at = dpr % 1 === 0 ? start : Qt.point(start.x + whole(p.x), start.y + whole(p.y))
    }
    onMovedChanged: settle()
    onStartChanged: settle()

    TextMetrics {
        id: metrics

        font.family: root.bar.theme.bar.iconFont.family
        font.pixelSize: 200
        text: root.glyph
    }
    TextMetrics {
        id: most

        font: metrics.font
        text: root.largest
    }

    Shape {
        x: root.at.x + (root.tight ? 0 : (root.side - root.ink.width * root.k) / 2)
        y: root.at.y + (root.side - root.ink.height * root.k) / 2
        scale: root.k
        transformOrigin: Item.TopLeft
        preferredRendererType: Shape.CurveRenderer
        visible: root.glyph !== ""

        ShapePath {
            fillColor: root.color
            fillRule: ShapePath.WindingFill
            strokeColor: root.color
            strokeWidth: root.thicker > 0 ? 2 * root.thicker / root.k : -1

            // its y is the top of the ink, its x is not the left of it
            PathText {
                x: -root.ink.x
                y: root.own.y - root.ink.y
                font: metrics.font
                text: root.glyph
            }
        }
    }
}
