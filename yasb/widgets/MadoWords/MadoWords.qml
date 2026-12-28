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
}
