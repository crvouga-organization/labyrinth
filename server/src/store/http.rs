//! Private Container callback only. There is no public route, TLS, redirect,
//! credential or proxy handling. Tests may bind a loopback port.
use std::{
    io::{self, BufRead, BufReader, Read, Write},
    net::{TcpStream, ToSocketAddrs},
    thread,
    time::Duration,
};
use wire::Result;

pub(super) const MAX_SAVE: usize = 1 << 20;
const TIMEOUT: Duration = Duration::from_secs(2);

pub(crate) struct Http {
    authority: String,
    host: String,
    port: u16,
}

impl Http {
    pub fn new(url: &str) -> Result<Self> {
        let authority = url
            .strip_prefix("http://")
            .ok_or("LABYRINTH_STORE requires private HTTP")?;
        let authority = authority.strip_suffix('/').unwrap_or(authority);
        let (host, port) = match authority.rsplit_once(':') {
            Some((host, port)) if !port.ends_with(']') => (host, port.parse::<u16>()?),
            _ => (authority, 80),
        };
        if !matches!(host, "store.internal" | "127.0.0.1" | "localhost" | "[::1]") || port == 0 {
            return Err("expected store.internal or a loopback store".into());
        }
        Ok(Self {
            authority: authority.into(),
            host: host.trim_matches(['[', ']']).into(),
            port,
        })
    }

    pub fn load(&self) -> Result<Option<Vec<u8>>> {
        match self.request("GET", "/checkpoint", &[])? {
            (204, _) => Ok(None),
            (200, bytes) => Ok(Some(bytes)),
            (status, _) => Err(format!("private checkpoint read failed (HTTP {status})").into()),
        }
    }

    pub fn chart(&self) -> Result<Option<Vec<u8>>> {
        match self.request("GET", "/chart", &[])? {
            (204, _) => Ok(None),
            (200, bytes) => Ok(Some(bytes)),
            (status, _) => Err(format!("private chart read failed (HTTP {status})").into()),
        }
    }

    // A response can disappear after either database commits. Reuse the
    // identical generation, bytes and destination on every ambiguous write.
    pub fn write(&self, method: &str, path: &str, bytes: &[u8]) -> Result<bool> {
        for attempt in 0..3 {
            if attempt > 0 {
                thread::sleep(Duration::from_millis(50 * attempt));
            }
            match self.request(method, path, bytes) {
                Ok((204, _)) => return Ok(true),
                Ok((409, _)) => return Err("private store fenced this writer (HTTP 409)".into()),
                Ok((408 | 429 | 500..=599, _)) | Err(_) => continue,
                Ok((status, _)) => {
                    return Err(format!("private {method} failed (HTTP {status})").into());
                }
            }
        }
        Ok(false)
    }

    fn request(&self, method: &str, path: &str, body: &[u8]) -> io::Result<(u16, Vec<u8>)> {
        let mut socket = (self.host.as_str(), self.port)
            .to_socket_addrs()?
            .find_map(|addr| TcpStream::connect_timeout(&addr, TIMEOUT).ok())
            .ok_or_else(|| io::Error::other("private store unavailable"))?;
        let timeout = if path == "/chart" {
            Duration::from_secs(30)
        } else {
            TIMEOUT
        };
        socket.set_write_timeout(Some(timeout))?;
        socket.set_read_timeout(Some(timeout))?;
        write!(
            socket,
            "{method} {path} HTTP/1.1\r\nHost: {}\r\nConnection: close\r\n",
            self.authority
        )?;
        // Cloudflare forwards even Content-Length: 0 as a body stream. A
        // streamed GET is invalid when forwarded to the Durable Object.
        if method != "GET" {
            write!(
                socket,
                "Content-Type: application/octet-stream\r\nContent-Length: {}\r\n",
                body.len()
            )?;
        }
        socket.write_all(b"\r\n")?;
        socket.write_all(body)?;
        response(
            BufReader::new(socket),
            if path == "/chart" {
                wire::chart::MAX_BYTES
            } else {
                MAX_SAVE
            },
        )
    }
}

fn bad() -> io::Error {
    io::Error::new(io::ErrorKind::InvalidData, "invalid private store response")
}

fn line(r: &mut impl BufRead) -> io::Result<String> {
    let mut s = String::new();
    r.take(8192).read_line(&mut s)?;
    if !s.ends_with("\r\n") {
        return Err(bad());
    }
    s.truncate(s.len() - 2);
    Ok(s)
}

// Only a successful GET has a body. The Worker may frame its binary
// response with a fixed length or chunked encoding. Bound both before allocation.
fn response(mut r: impl BufRead, max: usize) -> io::Result<(u16, Vec<u8>)> {
    let status = line(&mut r)?;
    let mut words = status.split_ascii_whitespace();
    if !matches!(words.next(), Some("HTTP/1.1" | "HTTP/1.0")) {
        return Err(bad());
    }
    let code = words.next().ok_or_else(bad)?.parse().map_err(|_| bad())?;
    let mut length = None;
    let mut chunked = false;
    let mut headers = (&mut r).take(16384);
    loop {
        let s = line(&mut headers)?;
        if s.is_empty() {
            break;
        }
        let (k, v) = s.split_once(':').ok_or_else(bad)?;
        if k.eq_ignore_ascii_case("content-length") {
            if length.is_some() {
                return Err(bad());
            }
            length = Some(v.trim().parse::<usize>().map_err(|_| bad())?);
        } else if k.eq_ignore_ascii_case("transfer-encoding") {
            if !v.trim().eq_ignore_ascii_case("chunked") {
                return Err(bad());
            }
            chunked = true;
        }
    }
    let mut bytes = Vec::new();
    if code == 204 && (chunked || length.unwrap_or_default() != 0) {
        return Err(bad());
    }
    if code == 200 {
        if chunked == length.is_some() {
            return Err(bad());
        }
        loop {
            let size = if let Some(n) = length {
                n
            } else {
                let header = line(&mut r)?;
                usize::from_str_radix(header.split(';').next().unwrap_or_default(), 16)
                    .map_err(|_| bad())?
            };
            if size > max - bytes.len() {
                return Err(bad());
            }
            let start = bytes.len();
            bytes.resize(start + size, 0);
            r.read_exact(&mut bytes[start..])?;
            if !chunked {
                break;
            }
            if !line(&mut r)?.is_empty() {
                return Err(bad());
            }
            if size == 0 {
                break;
            }
        }
    }
    Ok((code, bytes))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn private_responses_require_complete_and_bounded_framing() {
        let read = |rest: &str| response(format!("HTTP/1.1 {rest}").as_bytes(), MAX_SAVE);
        assert_eq!(
            read("200 OK\r\nTransfer-Encoding: chunked\r\n\r\n2\r\nab\r\n1\r\nc\r\n0\r\n\r\n")
                .unwrap()
                .1,
            b"abc"
        );
        for rest in [
            "204 Empty\r\nContent-Length: 1\r\n\r\nx",
            "200 OK\r\nContent-Length: 2\r\n\r\nx",
            "200 OK\r\nContent-Length: 1048577\r\n\r\n",
            "200 OK\r\nTransfer-Encoding: chunked\r\n\r\n100001\r\n",
            "200 OK\r\nContent-Length: 1\r\nContent-Length: 2\r\n\r\nx",
        ] {
            assert!(read(rest).is_err());
        }
    }
}
