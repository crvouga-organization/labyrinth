#[path = "../../src/skerries/bank.rs"]
mod bank;
#[path = "../../generators/skerries/compile.rs"]
mod compiler;

fn main() {
    compiler::build()
}
