//! Extended headless survey. Even an uninhabitable island has a row and a
//! natural map here. These diagnostic files can never pass as release data.
use super::*;
use std::{io::Write,path::PathBuf};

pub(super) fn run(gallery:bool) {
    let mut args=env::args().skip(2);
    let mut output=None;
    let seeds:Vec<u64>=if gallery {
        let dir=PathBuf::from(args.next().expect("--study DIR [UNSEEN_SEEDS...]"));
        fs::create_dir_all(&dir).unwrap();
        let mut rows=fs::File::create(dir.join("survey.tsv")).unwrap();
        writeln!(rows,"seed\tresult\tscore\tfetch\tdepth\tfresh\tdry\tgrade\tflow\thead\tpower\tmarked\thazards\ttrips\tlots\trank\tprospects").unwrap();
        output=Some((rows,fs::File::create(dir.join("survey.raw")).unwrap()));
        (0..PAGES as u64).chain(args.map(|s|s.parse().unwrap())).collect()
    }else{
        let first:u64=args.next().expect("--audit FIRST COUNT").parse().unwrap();
        let count:u64=args.next().expect("--audit FIRST COUNT").parse().unwrap();
        (0..count).map(|k|first.wrapping_add(k)).collect()
    };
    let mut failures=0;
    let mut floor=f32::INFINITY;
    let mut low=0;
    for &seed in &seeds {
        let rock=geology::erode(seed);
        let land=river::drain(seed,&rock,0.);
        let result=choices::settle(&land,None);
        let mut bytes=Vec::with_capacity(PAGE);
        land.write(seed,result.as_ref().map(|s|s.site).unwrap_or_default(),&mut bytes);
        let row=match result {
            Ok(plan)=>{
                verify::certify(seed,&land,&plan,Page(&bytes));
                let a=plan.port;
                let m=plan.mill;
                if a.score<floor {floor=a.score;low=seed;}
                format!("{seed}\tok\t{:.2}\t{:.2}\t{:.2}\t{:.1}\t{:.3}\t{:.3}\t{:.3}\t{:.3}\t{:.2}\t{}\t{}\t{}\t{}\t{}\t{}",
                    a.score,a.fetch,a.depth,a.fresh,a.dry,a.grade,m.flow,m.head,m.power,
                    plan.marked,plan.hazards,plan.trade,plan.lots,plan.rank,plan.prospects)
            },
            Err(why)=>{
                failures+=1;
                eprintln!("no settlement on {seed}: {why:?}");
                format!("{seed}\t{why:?}")
            }
        };
        if let Some((rows,raw))=output.as_mut() {
            writeln!(rows,"{row}").unwrap();
            raw.write_all(&bytes).unwrap();
        }
    }
    eprintln!("{} surveys, {failures} failures, lowest landing score {floor:.1} on {low}",seeds.len());
    assert_eq!(failures,0,"incomplete survey");
}
