//! Shared stock is followed by the foundations for each independent
//! port. Only the selected page needs to be decoded into vertex buffers.
use lab_paint::Paint;
use wire::port::current::installed;

pub const MAGIC: &[u8; 8] = b"MILLU001";
pub const LIMIT: usize = 4_000_000;
pub const GROUPS: usize = 3;
pub const STOCK: usize = 2 + 4 + GROUPS;
pub fn table() -> usize {
    4 * (STOCK + installed().len() + 1)
}

pub fn mesh(data: &[u8], index: usize) -> Paint {
    let at = |i: usize| u32::from_le_bytes(data[i * 4..i * 4 + 4].try_into().unwrap()) as usize;
    let (a, b) = (at(index), at(index + 1));
    assert!(
        a >= table() && a < b && b <= data.len(),
        "corrupt mill directory"
    );
    let (mut mesh, detail): (Paint, Vec<[f32; 2]>) =
        bincode::deserialize(&data[a..b]).expect("corrupt mill mesh");
    mesh.detail = detail;
    assert_eq!(mesh.points.len(), mesh.normals.len());
    assert_eq!(mesh.points.len(), mesh.colors.len());
    assert!(mesh.detail.is_empty() || mesh.points.len() == mesh.detail.len());
    assert!(mesh.indices.len().is_multiple_of(3));
    assert!(
        mesh.indices
            .iter()
            .all(|&i| (i as usize) < mesh.points.len())
    );
    mesh
}
