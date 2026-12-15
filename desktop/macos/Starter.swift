import AppKit

// Finder and Launch Services deliver open events before didFinishLaunching.
// Forward one argument unchanged. Only the Rust launcher reads private tickets.
@MainActor
@main
final class Starter: NSObject, NSApplicationDelegate {
    private var started = false

    static func main() {
        let app = NSApplication.shared
        let delegate = Starter()
        app.delegate = delegate
        app.setActivationPolicy(.accessory)
        withExtendedLifetime(delegate) { app.run() }
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        guard urls.count == 1, let url = urls.first else { return }
        if url.isFileURL && url.pathExtension == "labyrinth" {
            launch([url.path])
        } else if url.scheme == "labyrinth" && url.host == "join" {
            launch([url.absoluteString])
        }
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        launch([])
    }

    private func launch(_ arguments: [String]) {
        guard !started else { return }
        started = true
        let child = Process()
        child.executableURL = Bundle.main.bundleURL.appendingPathComponent("Contents/MacOS/launcher")
        child.arguments = arguments
        do {
            try child.run()
        } catch {
            let alert = NSAlert()
            alert.messageText = "Labyrinth could not open."
            alert.informativeText = "Download and extract the desktop app again. Your saved rooms are separate."
            alert.runModal()
        }
        NSApp.terminate(nil)
    }
}
