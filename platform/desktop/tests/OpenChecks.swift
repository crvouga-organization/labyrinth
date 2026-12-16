import Foundation

// Exercise the actual sender without AppKit, a player or a bootstrap process.
@main
struct OpenChecks {
    static func main() throws {
        let fs = FileManager.default
        let root = fs.temporaryDirectory.resolvingSymlinksInPath().appendingPathComponent(UUID().uuidString)
        try fs.createDirectory(at: root, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        defer { try? fs.removeItem(at: root) }
        let file = root.appendingPathComponent("près du quai.labyrinth")
        try Data(repeating: 42, count: 256).write(to: file)
        let invitation = URL(string: "labyrinth://join/cutter_1-2")!
        let stream = OpenStream()
        func receive(_ expected: String) throws {
            let input = stream.pipe.fileHandleForReading
            let bytes = Data(expected.utf8)
            let header = try input.read(upToCount: 4)
            let body = try input.read(upToCount: bytes.count)
            precondition(header == Data([UInt8(bytes.count & 255), UInt8(bytes.count >> 8), 0, 0]) && body == bytes)
        }
        // Queue a Finder open before the reader exists, then reuse the pipe.
        stream.send([file])
        try receive(file.path)
        let deep = root.appendingPathComponent(String(repeating: "x", count: 120))
            .appendingPathComponent(String(repeating: "y", count: 120))
            .appendingPathComponent("seat.labyrinth")
        try fs.createDirectory(at: deep.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data([1]).write(to: deep)
        stream.send([deep])
        try receive(deep.path)
        stream.send([file, invitation])
        stream.send([invitation])
        try receive(invitation.absoluteString)
        stream.send([file])
        try receive(file.path)

        let prefix = "labyrinth://join/"
        precondition(OpenStream.frame(URL(string: prefix + String(repeating: "r", count: 32))!) != nil)
        for item in ["", "X", "room/", "%2F", "room?ticket=123", "room#fragment",
                     "test%00", "abc.def", String(repeating: "r", count: 33)] {
            precondition(OpenStream.frame(URL(string: prefix + item)!) == nil)
        }
        for item in ["https://example.invalid", "labyrinth://owner/join", "labyrinth://x@join/a",
                     "file://remote" + file.absoluteString.dropFirst(7), file.absoluteString + "?id=42",
                     file.absoluteString + "#fragment", root.absoluteString + "/%00.labyrinth",
                     root.absoluteString + "/../" + root.lastPathComponent + "/pr%C3%A8s%20du%20quai.labyrinth"] {
            precondition(OpenStream.frame(URL(string: item)!) == nil)
        }
        let link = root.appendingPathComponent("other.labyrinth")
        try fs.createSymbolicLink(at: link, withDestinationURL: file)
        precondition(OpenStream.frame(link) == nil)
        try fs.removeItem(at: link)
        try fs.createSymbolicLink(at: link, withDestinationURL: root)
        precondition(OpenStream.frame(link.appendingPathComponent(file.lastPathComponent)) == nil)
        try fs.removeItem(at: link)
        try fs.linkItem(at: file, to: link)
        precondition(OpenStream.frame(link) == nil)
        try fs.removeItem(at: link)
        try fs.createDirectory(at: link, withIntermediateDirectories: false)
        precondition(OpenStream.frame(link) == nil)
        try fs.removeItem(at: link)
        precondition(mkfifo(link.path, 0o600) == 0 && OpenStream.frame(link) == nil)
        for length in [0, 257] {
            try Data(repeating: 65, count: length).write(to: file)
            precondition(OpenStream.frame(file) == nil)
        }
        print("Cold and warm opens passed on an isolated pipe. No application launched.")
    }
}
