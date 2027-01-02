// madomakase: battery, YASB's own widget; hidden on PCs without one.
// Every option: yasbc addons install Battery (writes them to widgets\Battery in YASB's config folder).
import Yasb.Widgets
import "../MadoIcon"

Battery {
    id: shown

    settings {
        batteryIcons: ["\uDB80\uDC8E", "\uDB80\uDC7A", "\uDB80\uDC7C", "\uDB80\uDC7E", "\uDB80\uDC80", "\uDB80\uDC79"]
        chargingIcons: ["\uDB80\uDE41"]
        blinkCharging: false
        criticalThreshold: 15
        updateInterval: 30000
    }

    MadoBeside { widget: shown }
}
