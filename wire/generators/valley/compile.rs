//! A connected, braided plan cut into the exposed beds. Growing Tree
//! chooses a mixture of peripheral and recent cells. Every open seam must
//! admit a walker on the survey. No reserved solution corridor.
//! https://weblog.jamisbuck.org/2011/1/27/maze-generation-growing-tree-algorithm.html
use wire::{P,p,stream,harbor,region::{self,strata::Formation},valley::{PAGES,grid::*}};

type Plan=[u8;BAYS];
type Stone=[i16;5];
fn height(page:u64,q:P)->f32 {region::height(page,q.x,q.z)}
fn address(seed:u64, f:Formation, i:usize)->bool {
    let q=centre(i);
    if inside_yard(q) {return false;}
    let lateral=q.x-f.gate.center.x;
    let margin=(lateral.abs()/75.).min(1.);
    let bend=(seed as f32*2.28+q.z*0.043).sin();
    let flank=q.x-f.shoulder*(q.z*0.14+11.*bend);
    let edge=f.width+f.heading*q.z*0.42+15.*bend + 5.*(0.21*q.z + seed as f32).cos();
    let lip=(lateral*0.058+f.heading*17.).sin()*12. + 0.072*lateral.abs();
    let low=f.gate.center.z + margin*(lip + f.heading*lateral*0.32);
    let high=63. - (q.x.abs()/12.) - 9.*(0.051*q.x+seed as f32).cos();
    flank.abs()<=edge && q.z>=low && q.z<high && height(seed,q)>harbor::SEA+1.
}

fn slope(seed:u64, a:P,b:P)->bool {
    let dir=(b-a).unit();
    let normal=p(-dir.z,dir.x);
    for dx in [-0.85,0.,0.85] {
        let from=a+normal*dx;
        let mut last=height(seed,from);
        for j in 1..=8 {
            let q=from+dir*j as f32;
            let h=height(seed,q);
            if (h-last).abs()>0.61 || h<harbor::SEA+0.5 {return false;}
            last=h;
        }
    }
    true
}

fn carve(cells:&mut Plan,i:usize,d:usize) {
    let j=step(i,d).unwrap();
    cells[i]|= ACTIVE | 1<<d;
    cells[j]|= ACTIVE | 1<<((d+2)%4);
}

fn grow(page:u64, f:Formation)->Plan{
    let first=index(f.gate.center+p(0.,4.)).unwrap();
    let intake=index(p(0.,region::WALL_START-4.)).unwrap();
    let mut graph=[0_u8;BAYS];
    let mut cells=[0_u8;BAYS];
    let inside:[bool;BAYS]=std::array::from_fn(|i|address(page,f,i));
    for i in 0..BAYS {
        if !inside[i] {continue;}
        for d in 0..2 {
            if let Some(j)=step(i,d) && inside[j] && slope(page,centre(i),centre(j)){
                carve(&mut graph,i,d);
            }
        }
    }
    let mut key=stream(page,0x5752);
    let winding=30+key%48;
    let mut pick=|n:usize| {
        key=stream(key,379);
        (key%n as u64)as usize
    };
    let mut frontier=vec![first];
    cells[first]=ACTIVE;
    while !frontier.is_empty() {
        let k=if pick(100)<winding as usize {frontier.len()-1} else {pick(frontier.len())};
        let i=frontier[k];
        let mut exits=[0usize;4];
        let mut n=0;
        for d in 0..4 {
            if graph[i]&(1<<d)!=0 && cells[step(i,d).unwrap()]==0 {
                exits[n]=d;
                n+=1;
            }
        }
        if n==0 {
            frontier.swap_remove(k);
        } else {
            let d=exits[pick(n)];
            carve(&mut cells,i,d);
            frontier.push(step(i,d).unwrap());
        }
    }
    assert_ne!(cells[intake],0,"island {page}: high pass and waterworks are disconnected ({} bays reached)",cells.iter().filter(|&&c|c!=0).count());
    // Breaches form most often at wet, low joints and in blind alleys.
    // They are independent of the trip to the cistern.
    for i in 0..BAYS {
        if cells[i]==0 {continue;}
        let q=centre(i);
        let soil=wire::basin::island_soil(page,q.x,q.z).unwrap();
        let pressure=(12.+soil.runoff*22.+soil.damp*16.) as usize;
        for d in 0..2 {
            let blind=(cells[i]&15).count_ones()==1;
            if graph[i]&(1<<d)!=0 && cells[i]&(1<<d)==0 && pick(100)<pressure+if blind{19}else{0} {
                carve(&mut cells,i,d);
            }
        }
    }
    cells
}

fn word(v:f32)->i16 {
    assert!(v.is_finite() && v.abs()<327.6);
    (v*100.).round()as i16
}

fn courses(page:u64, f:Formation, cells:&Plan)->Vec<Stone>{
    let mut out=vec![];
    let gate=f.gate;
    let landing=p(0.,region::WALL_START);
    for (i,&open) in cells.iter().enumerate(){
        if open==0 {continue;}
        for (d,(dx,dz)) in EDGES.into_iter().enumerate() {
            let neighbour=step(i,d).filter(|&n|cells[n]!=0);
            if open&(1<<d)!=0 || neighbour.is_some_and(|j| j<i) {continue;}
            let axis=p(dx as f32,dz as f32);
            let tangent=p(axis.z,-axis.x);
            let cross=centre(i)+axis*(SPAN*0.5);
            let sill=cross==gate.center;
            let cut=cross==landing;
            let noise=stream(page, 4193+4*i as u64+d as u64);
            let bed=(0.05*cross.x + 0.031*cross.z+page as f32).sin();
            let outer=neighbour.is_none();
            let thick=if outer {1.03}else{0.68+0.08*((noise>>6)%4)as f32};
            let reach=SPAN*0.5+0.55;
            let mut emit=|l:f32,r:f32| {
                let a=cross+tangent*l-axis*thick;
                let b=cross+tangent*r+axis*thick;
                let low=p(a.x.min(b.x),a.z.min(b.z));
                let high=p(a.x.max(b.x),a.z.max(b.z));
                let mut y=f32::NEG_INFINITY;
                for across in [-thick,0.,thick] {
                    for k in 0..=6 {
                        y=y.max(height(page,cross+axis*across+tangent*(l+(r-l)*k as f32/6.)));
                    }
                }
                let parapet=if outer {5.13}else{3.30} + 0.74*bed + (noise%8)as f32*0.17;
                let top=if sill {gate.base+10.95} else {y+parapet};
                out.push([word(low.x),word(low.z),word(high.x),word(high.z),word(top)]);
            };
            if sill || cut {
                let half=if cut {2.58} else {gate.half_width};
                emit(-reach,-half);
                emit(half,reach);
            } else {
                emit(-reach,reach);
            }
        }
    }
    out
}

fn page(seed:u64)->Vec<u8>{
    let f=Formation::for_page(seed);
    let cells=grow(seed,f);
    let blocks=courses(seed,f,&cells);
    let mut data=vec![];
    let bays=cells.iter().filter(|&&u|u!=0).count();
    let joins=cells.iter().map(|c|(c&15).count_ones()as usize).sum::<usize>()/2;
    let loops=joins+1-bays;
    println!("page {seed}  {bays} bays  {loops} loops  {} walls  sill {:?}",blocks.len(),f.gate.center);
    assert!(bays>240 && loops>30 && blocks.len()<=MAX_RUNS,"undersized or over-budget works for page {seed}");
    data.extend((blocks.len()as i16).to_le_bytes());
    for v in [f.gate.center.x,f.gate.center.z,f.gate.base,f.divide] {data.extend(word(v).to_le_bytes());}
    for k in 0..SAMPLES {data.extend(word(f.path(region::MILL_END+k as f32*2.)).to_le_bytes());}
    data.extend(cells);
    for v in blocks.into_iter().flatten(){data.extend(v.to_le_bytes());}
    data
}
pub fn build(){
    let mut bytes=FORMAT.to_vec();
    for page_id in 0..PAGES {bytes.extend(page(page_id as u64));}
    bytes.extend(blake3::hash(&bytes).as_bytes());
    std::fs::write(std::env::args().nth(1).unwrap(),bytes).unwrap();
}

#[test]
fn replay_produces_the_same_bays_across_the_full_bank() {
    let mut distinct=std::collections::BTreeSet::new();
    for id in 0..PAGES as u64 {
        let a=page(id);
        assert_eq!(a,page(id));
        assert!(distinct.insert(a));
    }
}
