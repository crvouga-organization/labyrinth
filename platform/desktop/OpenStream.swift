import Foundation

// Launch Services may deliver the first open before didFinishLaunching. The
// pipe exists for the lifetime of the delegate, including that first event.
final class OpenStream {
    let pipe = Pipe()
    private let writer = DispatchQueue(label: "dev.chrisvouga.labyrinth.open")
    private let available = DispatchSemaphore(value: 4)

    func send(_ urls: [URL]) {
        guard urls.count == 1, let url = urls.first,
              url.absoluteString.utf8.count <= 3 * 8192 + 7,
              available.wait(timeout: .now()) == .success else { return }
        let output = pipe.fileHandleForWriting
        writer.async { [available] in
            defer { available.signal() }
            guard let frame = Self.frame(url) else { return }
            // Never block AppKit on filesystem access or a stalled reader.
            do { try output.write(contentsOf: frame) }
            catch { try? output.close() } // Don't resume a partial frame.
        }
    }

    static func frame(_ url: URL) -> Data? {
        let text: String
        if url.isFileURL {
            guard url.absoluteString.hasPrefix("file:///"),
                  let parts = URLComponents(url: url, resolvingAgainstBaseURL: false),
                  parts.query == nil, parts.fragment == nil,
                  let path = parts.percentEncodedPath.removingPercentEncoding,
                  path.utf8.count <= 8192, path.hasSuffix(".labyrinth"),
                  path.rangeOfCharacter(from: .controlCharacters) == nil else { return nil }
            var current = ""
            for part in path.dropFirst().split(separator: "/", omittingEmptySubsequences: false) {
                guard !part.isEmpty, part != ".", part != ".." else { return nil }
                current += "/" + part
                guard let attrs = try? FileManager.default.attributesOfItem(atPath: current),
                      let type = attrs[.type] as? FileAttributeType else { return nil }
                if current == path {
                    guard type == .typeRegular, let size = attrs[.size] as? Int,
                          (1...256).contains(size), attrs[.referenceCount] as? Int == 1 else { return nil }
                } else if type != .typeDirectory { return nil }
            }
            text = path
        } else {
            let prefix = "labyrinth://join/"
            text = url.absoluteString
            let room = text.utf8.dropFirst(prefix.utf8.count)
            guard text.hasPrefix(prefix), (1...32).contains(room.count),
                  room.allSatisfy({ (97...122).contains($0) || (48...57).contains($0) ||
                                    $0 == 45 || $0 == 95 }) else { return nil }
        }
        var length = UInt32(text.utf8.count).littleEndian
        var frame = withUnsafeBytes(of: &length) { Data($0) }
        frame.append(contentsOf: text.utf8)
        return frame
    }
}
