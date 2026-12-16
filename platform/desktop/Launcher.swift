import AppKit
import Darwin

// Own only Launch Services and the document pipe. The bootstrap supervises
// one verified player, which owns the Dock icon, window and all game UI.
@MainActor
@main
final class Launcher: NSObject, NSApplicationDelegate {
    private let opens = OpenStream()
    private let bootstrap = Process()

    static func main() {
        let app = NSApplication.shared
        let delegate = Launcher()
        // A normal close may race the first or last Finder event. Suppress
        // SIGPIPE only on our write descriptor, before accepting any events.
        guard fcntl(delegate.opens.pipe.fileHandleForWriting.fileDescriptor,
                    F_SETNOSIGPIPE, 1) != -1 else { return }
        app.delegate = delegate
        app.setActivationPolicy(.accessory)
        withExtendedLifetime(delegate) { app.run() }
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        opens.send(urls)
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        bootstrap.executableURL = Bundle.main.bundleURL
            .appendingPathComponent("Contents/Helpers/Labyrinth.Bootstrap")
        bootstrap.arguments = ["--open-stream"]
        bootstrap.standardInput = opens.pipe
        bootstrap.terminationHandler = { _ in
            DispatchQueue.main.async { NSApp.terminate(nil) }
        }
        do { try bootstrap.run() }
        catch { NSApp.terminate(nil) }
    }
}
