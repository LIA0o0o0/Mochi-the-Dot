// Watch the current output volume, never the keyboard. Ubuntu's PipeWire
// Pulse server implements the same client API as PulseAudio on 22.04.
#include <pulse/pulseaudio.h>
#include <time.h>

static pa_mainloop *loop;
static pa_context *ctx;
static pa_volume_t level;
static int muted, ready, changed, pending;
static uint32_t idx;
static time_t retry;

static void sink(pa_context *c, const pa_sink_info *s, int end, void *userdata) {
    if (end) { pending = 0; return; }
    if (!s) return;
    pa_volume_t v = pa_cvolume_avg(&s->volume);
    if (ready && idx == s->index && (v != level || s->mute != muted)) changed = 1;
    level = v;
    muted = s->mute;
    idx = s->index;
    ready = 1;
}

static void query(pa_context *c) {
    if (pending) return;
    pa_operation *op = pa_context_get_sink_info_by_name(c, NULL, sink, NULL);
    if (op) { pending = 1; pa_operation_unref(op); }
}

static void event(pa_context *c, pa_subscription_event_type_t t, uint32_t i, void *data) {
    query(c);
}

static void state(pa_context *c, void *data) {
    if (pa_context_get_state(c) != PA_CONTEXT_READY) return;
    pa_context_set_subscribe_callback(c, event, NULL);
    pa_operation *op = pa_context_subscribe(c, PA_SUBSCRIPTION_MASK_SINK | PA_SUBSCRIPTION_MASK_SERVER, NULL, NULL);
    if (op) pa_operation_unref(op);
    query(c);
}

int mochi_volume_changed(void) {
    if (!loop) {
        if (time(NULL) < retry) return 0;
        loop = pa_mainloop_new();
        if (!loop) return 0;
        ctx = pa_context_new(pa_mainloop_get_api(loop), "Mochi volume events");
        if (!ctx) goto close;
        pa_context_set_state_callback(ctx, state, NULL);
        if (pa_context_connect(ctx, NULL, PA_CONTEXT_NOAUTOSPAWN, NULL) < 0) goto close;
    }
    for (int i = 0; i < 4; i++) {
        if (pa_mainloop_iterate(loop, 0, NULL) <= 0) break;
    }
    if (!PA_CONTEXT_IS_GOOD(pa_context_get_state(ctx))) goto close;
    int result = changed;
    changed = 0;
    return result;
close:
    if (ctx) { pa_context_disconnect(ctx); pa_context_unref(ctx); ctx = NULL; }
    pa_mainloop_free(loop);
    loop = NULL;
    ready = changed = pending = 0;
    retry = time(NULL) + 10;
    return 0;
}
