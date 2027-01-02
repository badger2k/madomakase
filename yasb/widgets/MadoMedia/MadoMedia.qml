// madomakase: what is playing, YASB's own widget. Click: popup with cover, timeline and controls.
// Every option: yasbc addons install Media (writes them to widgets\Media in YASB's config folder).
import Yasb.Widgets
import "../MadoIcon"

Media {
    id: shown

    settings {
        showThumbnail: false
        showArtist: true
        icon: "\uDB81\uDC0A"
        maxLabelWidth: 340
        popupWidth: 320
        imageRadius: 0
    }

    MadoBeside { widget: shown }
}
