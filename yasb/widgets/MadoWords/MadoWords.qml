// madomakase: its words in the language chosen (Lang.cs writes words.json; without that file: English). Not a widget: a part for them.
//
//   import "../MadoWords"
//   readonly property MadoWords lang: MadoWords {}
//   function t(s: string): string { return lang.t(s) }
import QtQml
import Yasb

QtObject {
    readonly property var words: {
        try {
            const path = Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\words.json"
            return FileStore.exists(path) ? JSON.parse(FileStore.read(path)) : {}
        } catch (e) {
            return {}
        }
    }
    // spaces around the text stay as they are
    function t(s: string): string {
        const bare = s.trim()
        return words[bare] ? s.replace(bare, () => words[bare]) : s
    }
    // a date as the region writes it: "12 Jan" in English, "12. Jan." in German and wherever else a dot follows the day
    function dots(region: var): bool { return /d\./.test(region.dateFormat(Locale.LongFormat)) }
    function date(region: var, day: date, format: string): string { return region.toString(day, dots(region) ? format.replace(/(^|[^d])d(?=$| MMM)/, "$1d.") : format) }
}
