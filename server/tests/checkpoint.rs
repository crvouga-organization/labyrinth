use server::Room;

#[test]
fn an_active_save_has_exactly_one_writer() {
    let dir = std::env::temp_dir().join(format!("mill-lease-{}", std::process::id()));
    let path = dir.join("expedition.save");
    let first = Room::open(7, Some(path.clone())).unwrap();
    assert!(Room::open(7, Some(path.clone())).is_err());
    drop(first);
    drop(Room::open(7, Some(path)).unwrap());
    std::fs::remove_dir_all(dir).unwrap();
}
