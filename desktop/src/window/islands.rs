//! Decimal seeds deliberately use a separate field from invitations. A
//! player can always reopen the same expedition without copying a path.
use super::*;
use crate::session::world_seed;
use std::time::Instant;

#[derive(Default)]
pub(super) struct Picker {
    pub open: bool,
    pub saved: Vec<u64>,
    pub started: Option<Instant>,
    seed: String,
}

impl Title {
    fn sail(&mut self) {
        match world_seed(&self.islands.seed) {
            Ok(seed) => {
                self.islands.seed = seed.to_string();
                self.dispatch(Ok(Action::Play(Destination::Island(seed))));
                if self.busy {
                    self.islands.started = Some(Instant::now());
                }
            }
            Err(e) => self.dispatch(Err(e)),
        }
    }

    pub(super) fn island_page(&mut self, ui: &mut egui::Ui, origin: Pos2) {
        let rect = |x, y, w, h| Rect::from_min_size(origin + vec2(x, y), vec2(w, h));
        let text = |y: f32, title: &str, font, color| {
            ui.painter()
                .text(origin + vec2(0., y), Align2::LEFT_TOP, title, font, color);
        };
        if let Some(started) = self.islands.started {
            let seconds = started.elapsed().as_secs();
            text(
                154.,
                "Preparing your world",
                FontId::proportional(24.),
                PAPER,
            );
            text(
                194.,
                &format!("Seed  {}", self.islands.seed),
                FontId::monospace(16.),
                MUTED,
            );
            text(
                254.,
                &format!("Survey    {:02}:{:02}", seconds / 60, seconds % 60),
                FontId::proportional(15.),
                SAFFRON,
            );
            ui.put(
                rect(275., 247., 29., 29.),
                egui::Spinner::new().color(SAFFRON),
            );
            ui.put(
                rect(0., 292., 308., 108.),
                egui::Label::new(RichText::new(&self.status).size(17.).color(PAPER)).wrap(),
            );
            return;
        }
        text(150., "Solo world", FontId::proportional(23.), PAPER);
        ui.scope(|ui| {
            if self.busy {
                ui.disable();
            }
            if ui
                .put(rect(232., 147., 76., 34.), button("Back", false))
                .clicked()
                || (ui.is_enabled() && ui.input(|i| i.key_pressed(egui::Key::Escape)))
            {
                self.islands.open = false;
                if self.error {
                    self.error = false;
                    self.status.clear();
                }
                return;
            }
            if !self.playable {
                ui.disable();
            }
            ui.visuals_mut().extreme_bg_color = Color32::from_rgb(12, 37, 46);
            let field = ui.put(
                rect(0., 194., 211., 42.),
                egui::TextEdit::singleline(&mut self.islands.seed)
                    .font(FontId::monospace(15.))
                    .hint_text(RichText::new("World seed").color(MUTED))
                    .margin(egui::Margin::symmetric(10, 11))
                    .text_color(PAPER),
            );
            if field.changed() {
                self.error = false;
            }
            if ui
                .put(rect(221., 194., 87., 42.), button("Random", false))
                .clicked()
            {
                match crate::session::world_entropy() {
                    Ok(seed) => {
                        self.islands.seed = seed.to_string();
                        self.error = false;
                    }
                    Err(e) => self.dispatch(Err(e)),
                }
            }
            if self.islands.saved.is_empty() {
                ui.put(
                    rect(0., 242., 308., 42.),
                    egui::Label::new(
                        RichText::new("Choose a number from 0 to 18446744073709551615.")
                            .size(14.)
                            .color(MUTED),
                    )
                    .wrap(),
                );
            } else {
                ui.scope_builder(
                    egui::UiBuilder::new().max_rect(rect(0., 248., 308., 36.)),
                    |ui| {
                        ui.spacing_mut().interact_size.y = 32.;
                        egui::ComboBox::from_id_salt("saved_islands")
                            .width(308.)
                            .selected_text(
                                RichText::new("Choose a saved world").size(15.).color(PAPER),
                            )
                            .show_ui(ui, |ui| {
                                for seed in &self.islands.saved {
                                    let label = seed.to_string();
                                    if ui
                                        .selectable_value(
                                            &mut self.islands.seed,
                                            label.clone(),
                                            RichText::new(label).monospace(),
                                        )
                                        .clicked()
                                    {
                                        self.error = false;
                                    }
                                }
                            });
                    },
                );
            }
            let known = world_seed(&self.islands.seed)
                .is_ok_and(|seed| self.islands.saved.binary_search(&seed).is_ok());
            let action = if known {
                "Continue world"
            } else {
                "Create world"
            };
            if self.islands.seed.trim().is_empty() {
                ui.disable();
            }
            let enter = field.lost_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter));
            if ui
                .put(rect(0., 296., 308., 44.), button(action, true))
                .clicked()
                || (enter && ui.is_enabled())
            {
                self.sail();
            }
        });
        let (message, color) = if self.busy || self.error {
            (
                self.status.as_str(),
                if self.error { SAFFRON } else { MUTED },
            )
        } else {
            (
                "Each seed has its own save. Enter it again to return. Your usual solo voyage stays separate.",
                MUTED,
            )
        };
        ui.scope_builder(
            egui::UiBuilder::new().max_rect(rect(0., 356., 308., 78.)),
            |ui| {
                egui::ScrollArea::vertical().max_height(78.).show(ui, |ui| {
                    ui.label(RichText::new(message).size(14.).color(color));
                });
            },
        );
    }
}

#[test]
fn the_native_editor_sends_the_exact_seed_and_recovers_to_continue() {
    use egui::{Event as Input, PointerButton};
    use std::sync::mpsc;
    let ctx = egui::Context::default();
    let (events, receive) = mpsc::channel();
    let (send, commands) = mpsc::channel();
    let mut title = Title {
        photo: ctx.load_texture(
            "test",
            egui::ColorImage::filled([2, 2], INK),
            Default::default(),
        ),
        resume: true,
        previous: false,
        text: String::new(),
        islands: Picker::default(),
        status: String::new(),
        busy: false,
        playable: true,
        online: false,
        error: false,
        events: receive,
        send,
    };
    let draw = |app: &mut Title, events| {
        let input = egui::RawInput {
            screen_rect: Some(Rect::from_min_size(Pos2::ZERO, vec2(920., 556.))),
            events,
            ..Default::default()
        };
        let mut output = ctx.run_ui(input, |ui| {
            eframe::App::ui(app, ui, &mut eframe::Frame::_new_kittest());
        });
        // This accessibility/input fixture has no GPU to upload textures to.
        output.textures_delta.clear();
    };
    let click = |app: &mut Title, pos| {
        draw(app, vec![Input::PointerMoved(pos)]);
        for pressed in [true, false] {
            draw(
                app,
                vec![Input::PointerButton {
                    pos,
                    button: PointerButton::Primary,
                    pressed,
                    modifiers: egui::Modifiers::NONE,
                }],
            );
        }
        draw(app, vec![]);
    };
    draw(&mut title, vec![]);
    click(&mut title, pos2(302., 236.));
    assert!(title.islands.open);
    click(&mut title, pos2(148., 277.));
    draw(&mut title, vec![Input::Text(u64::MAX.to_string())]);
    click(&mut title, pos2(217., 379.));
    assert!(matches!(
        commands.try_recv(),
        Ok(Action::Play(Destination::Island(u64::MAX)))
    ));
    events
        .send(Event::Working("2/24  Shaping the coast and rivers".into()))
        .unwrap();
    click(&mut title, pos2(217., 379.));
    assert!(title.busy && title.status.starts_with("2/24"));
    assert!(commands.try_recv().is_err());
    events
        .send(Event::Problem("No navigable landing.".into()))
        .unwrap();
    draw(&mut title, vec![]);
    assert!(title.error && !title.busy && title.islands.started.is_none());
    assert_eq!(title.islands.seed, u64::MAX.to_string());
    click(&mut title, pos2(341., 226.));
    click(&mut title, pos2(138., 236.));
    assert!(matches!(
        commands.try_recv(),
        Ok(Action::Play(Destination::Local))
    ));
}
