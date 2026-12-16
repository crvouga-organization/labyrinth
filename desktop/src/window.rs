//! A native title screen. Input parsing and delivery work stay out of the renderer.
use crate::{
    driver::{Action, Event},
    os,
    session::Destination,
};
use anyhow::{Result, anyhow};
use eframe::egui::{
    self, Align2, Button, Color32, FontId, Pos2, Rect, RichText, Stroke, Vec2, pos2, vec2,
};
use std::{
    sync::mpsc::{Receiver, Sender},
    time::Duration,
};

mod islands;

const PAPER: Color32 = Color32::from_rgb(255, 239, 200);
const SAFFRON: Color32 = Color32::from_rgb(255, 189, 95);
const INK: Color32 = Color32::from_rgb(11, 33, 43);
const MUTED: Color32 = Color32::from_rgb(185, 208, 205);

/// A double click has no terminal to explain a locked or damaged profile.
pub fn notice(message: &str) -> Result<()> {
    struct Notice(String);
    impl eframe::App for Notice {
        fn ui(&mut self, ui: &mut egui::Ui, _frame: &mut eframe::Frame) {
            ui.painter().rect_filled(ui.max_rect(), 0, INK);
            ui.add_space(24.);
            ui.vertical_centered(|ui| {
                ui.set_max_width(380.);
                ui.label(RichText::new(&self.0).size(15.).color(PAPER));
                ui.add_space(20.);
                if ui
                    .add_sized(vec2(90., 32.), button("Close", true))
                    .clicked()
                {
                    ui.ctx().send_viewport_cmd(egui::ViewportCommand::Close);
                }
            });
        }
    }
    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default().with_inner_size([420., 156.]),
        ..Default::default()
    };
    let message = message.to_owned();
    eframe::run_native(
        "Labyrinth",
        options,
        Box::new(move |_| Ok(Box::new(Notice(message)))),
    )
    .map_err(|e| anyhow!("{e}"))
}

pub fn show(
    events: Receiver<Event>,
    send: Sender<Action>,
    resume: bool,
    previous: bool,
) -> Result<()> {
    let image =
        image::load_from_memory(include_bytes!("../../platform/lobby/village.webp"))?.into_rgba8();
    let pixels = egui::ColorImage::from_rgba_unmultiplied(
        [image.width() as usize, image.height() as usize],
        &image,
    );
    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_inner_size([920., 556.])
            .with_min_inner_size([550., 520.]),
        #[cfg(all(test, target_os = "linux"))]
        event_loop_builder: Some(Box::new(|builder| {
            use winit::platform::x11::EventLoopBuilderExtX11;
            builder.with_any_thread(true);
        })),
        ..Default::default()
    };
    eframe::run_native(
        "Labyrinth",
        options,
        Box::new(move |cc| {
            let photo = cc
                .egui_ctx
                .load_texture("harbor", pixels, egui::TextureOptions::LINEAR);
            Ok(Box::new(Title {
                photo,
                resume,
                previous,
                text: String::new(),
                islands: islands::Picker::default(),
                status: "Checking for updates…".into(),
                busy: true,
                playable: false,
                online: false,
                error: false,
                events,
                send,
            }))
        }),
    )
    .map_err(|e| anyhow!("{e}"))
}

#[cfg(all(test, target_os = "linux"))]
#[test]
#[ignore = "Use desktop/title.py on the private review display"]
fn native_title_controls() -> Result<()> {
    use std::sync::mpsc;
    let (events, display) = mpsc::channel();
    let (send, commands) = mpsc::channel();
    events.send(Event::Ready {
        status: "Study build   ·   Ready".into(),
        online: true,
        playable: true,
    })?;
    let controls = std::thread::spawn(move || -> Result<()> {
        let result = commands.recv_timeout(Duration::from_secs(8));
        let _ = events.send(Event::Finished);
        anyhow::ensure!(
            matches!(result,Ok(Action::Play(Destination::Hosted{room,ticket:None})) if room=="salt_7"),
            "Unexpected invitation."
        );
        Ok(())
    });
    show(display, send, true, true)?;
    controls.join().unwrap()
}

struct Title {
    photo: egui::TextureHandle,
    resume: bool,
    previous: bool,
    text: String,
    islands: islands::Picker,
    status: String,
    busy: bool,
    playable: bool,
    online: bool,
    error: bool,
    events: Receiver<Event>,
    send: Sender<Action>,
}

fn button(label: &str, primary: bool) -> Button<'static> {
    let (fill, text, stroke) = if primary {
        (SAFFRON, INK, Stroke::NONE)
    } else {
        (
            Color32::from_rgba_unmultiplied(18, 50, 58, 225),
            PAPER,
            Stroke::new(1., Color32::from_rgb(76, 100, 102)),
        )
    };
    Button::new(
        RichText::new(label.to_owned())
            .size(16.)
            .color(text)
            .strong(),
    )
    .fill(fill)
    .stroke(stroke)
    .corner_radius(5)
}

impl Title {
    fn dispatch(&mut self, action: Result<Action>) {
        match action.and_then(|action| {
            self.send
                .send(action)
                .map_err(|_| anyhow!("Reopen Labyrinth to try again."))
        }) {
            Ok(()) => {
                self.busy = true;
                self.error = false;
                self.status = "Preparing your expedition…".into();
            }
            Err(error) => {
                self.busy = false;
                self.error = true;
                self.status = error.to_string();
            }
        }
    }

    fn receive(&mut self, ui: &egui::Ui) {
        while let Ok(event) = self.events.try_recv() {
            self.error = false;
            match event {
                Event::Islands(seeds) => self.islands.saved = seeds,
                Event::Working(message) => {
                    self.busy = true;
                    self.status = message;
                }
                Event::Ready {
                    status,
                    online,
                    playable,
                } => {
                    self.playable = playable;
                    self.online = online;
                    self.busy = false;
                    self.status = status;
                }
                Event::Problem(message) => {
                    self.busy = false;
                    self.islands.started = None;
                    self.error = true;
                    self.status = message;
                }
                Event::Playing | Event::Finished => {
                    ui.ctx().send_viewport_cmd(egui::ViewportCommand::Close)
                }
            }
        }
    }

    fn paint(&self, ui: &egui::Ui, origin: Pos2) {
        let area = ui.max_rect();
        let painter = ui.painter();
        let frame = self.photo.resolution_vec2();
        let scale = (area.width() / frame.x).max(area.height() / frame.y);
        painter.image(
            self.photo.id(),
            Rect::from_center_size(area.center(), frame * scale),
            Rect::from_min_max(Pos2::ZERO, pos2(1., 1.)),
            Color32::WHITE,
        );
        // The same in-game image as the invitation page. Preserve the open
        // right side while keeping all controls legible even in direct sun.
        let mut wash = egui::Mesh::default();
        let steps = 24;
        for i in 0..=steps {
            let lo = area.left() + area.width() * i as f32 / steps as f32;
            let fraction = ((lo - origin.x - 224.) / (area.width() * 0.50)).clamp(0., 1.);
            let shade = 1. - (fraction * fraction * (3. - 2. * fraction));
            let alpha = (42. + 192. * shade) as u8;
            let color = Color32::from_rgba_unmultiplied(8, 29, 39, alpha);
            wash.colored_vertex(pos2(lo, area.top()), color);
            wash.colored_vertex(pos2(lo, area.bottom()), color);
            if i > 0 {
                wash.add_triangle(i * 2 - 2, i * 2 - 1, i * 2);
                wash.add_triangle(i * 2 - 1, i * 2, i * 2 + 1);
            }
        }
        painter.add(wash);
        let compass = origin + vec2(13., 12.);
        for i in 0..12 {
            let ray = Vec2::angled(i as f32 * std::f32::consts::TAU / 12.);
            let r = if i % 3 == 0 { 13. } else { 9. };
            painter.line_segment(
                [compass + ray * 5., compass + ray * r],
                Stroke::new(1.6, SAFFRON),
            );
        }
        painter.circle_filled(compass, 2.6, SAFFRON);
        painter.text(
            origin + vec2(37., 12.),
            Align2::LEFT_CENTER,
            "S A F F R O N    M I L L",
            FontId::proportional(12.),
            SAFFRON,
        );
        painter.text(
            origin + vec2(-3., 26.),
            Align2::LEFT_TOP,
            "Labyrinth",
            FontId::proportional(61.),
            PAPER,
        );
        painter.text(
            origin + vec2(0., 105.),
            Align2::LEFT_TOP,
            "Find the treasure. Bring it back to your boat.",
            FontId::proportional(15.),
            PAPER,
        );
    }
}

impl eframe::App for Title {
    fn ui(&mut self, ui: &mut egui::Ui, _frame: &mut eframe::Frame) {
        self.receive(ui);
        ui.ctx()
            .request_repaint_after(Duration::from_millis(if self.busy { 100 } else { 600 }));
        let area = ui.max_rect();
        let origin = area.min
            + vec2(
                (area.width() * 0.075).max(28.),
                (area.height() - 424.) * 0.47,
            );
        self.paint(ui, origin);
        if self.islands.open {
            self.island_page(ui, origin);
            return;
        }
        let width = 308.;
        let rect = |y, h| Rect::from_min_size(origin + vec2(0., y), vec2(width, h));
        if !self.busy
            && let Some(file) = ui
                .ctx()
                .input(|i| i.raw.dropped_files.first().map(|f| f.path().to_path_buf()))
        {
            self.dispatch(Destination::argument(file.as_os_str()).map(Action::Play));
        }
        ui.scope(|ui| {
            if self.busy || !self.playable {
                ui.disable();
            }
            let title = if self.resume {
                "Continue solo"
            } else {
                "Play solo"
            };
            if ui
                .put(
                    Rect::from_min_size(origin + vec2(0., 154.), vec2(149., 44.)),
                    button(title, true),
                )
                .clicked()
            {
                self.dispatch(Ok(Action::Play(Destination::Local)));
            }
            if ui
                .put(
                    Rect::from_min_size(origin + vec2(159., 154.), vec2(149., 44.)),
                    button("World by seed", false),
                )
                .clicked()
            {
                self.islands.open = true;
                self.error = false;
            }
        });
        ui.scope(|ui| {
            if self.busy {
                ui.disable();
            }
            if ui
                .put(rect(208., 40.), button("Create or manage rooms", false))
                .clicked()
            {
                match os::rooms() {
                    Ok(()) => ui.ctx().send_viewport_cmd(egui::ViewportCommand::Close),
                    Err(e) => self.dispatch(Err(e)),
                }
            }
        });
        ui.painter().text(
            origin + vec2(0., 271.),
            Align2::LEFT_TOP,
            "Join friends",
            FontId::proportional(14.),
            MUTED,
        );
        ui.scope(|ui| {
            if self.busy {
                ui.disable();
            }
            ui.visuals_mut().extreme_bg_color = Color32::from_rgb(12, 37, 46);
            let field = ui.put(
                Rect::from_min_size(origin + vec2(0., 295.), vec2(224., 38.)),
                egui::TextEdit::singleline(&mut self.text)
                    .hint_text(RichText::new("Invitation or room code").color(MUTED))
                    .char_limit(160)
                    .margin(egui::Margin::symmetric(10, 10))
                    .text_color(PAPER),
            );
            if !self.online || self.text.trim().is_empty() {
                ui.disable();
            }
            let submit = ui
                .put(
                    Rect::from_min_size(origin + vec2(233., 295.), vec2(75., 38.)),
                    button("Join", false),
                )
                .clicked();
            if ui.is_enabled()
                && (submit || (field.lost_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter))))
            {
                self.dispatch(Destination::parse(&self.text).map(Action::Play));
            }
        });
        let color = if self.error { SAFFRON } else { MUTED };
        if self.busy {
            ui.put(
                Rect::from_min_size(origin + vec2(0., 365.), vec2(19., 19.)),
                egui::Spinner::new().color(SAFFRON),
            );
        }
        let status = if self.busy {
            rect(355., 42.).shrink2(vec2(24., 0.))
        } else {
            rect(355., 42.)
        };
        ui.put(
            status,
            egui::Label::new(RichText::new(&self.status).size(13.).color(color)).wrap(),
        );
        ui.scope(|ui| {
            if self.busy {
                ui.disable();
            }
            let entry = |name: &str| {
                Button::new(RichText::new(name.to_string()).size(13.).color(PAPER)).frame(false)
            };
            if ui
                .put(
                    Rect::from_min_size(origin + vec2(-4., 407.), vec2(118., 23.)),
                    entry("Check for updates"),
                )
                .clicked()
            {
                self.dispatch(Ok(Action::Refresh));
            }
            if self.previous
                && ui
                    .put(
                        Rect::from_min_size(origin + vec2(155., 407.), vec2(138., 23.)),
                        entry("Use previous build"),
                    )
                    .clicked()
            {
                self.dispatch(Ok(Action::RollBack));
            }
        });
    }
}
