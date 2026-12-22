// The two slow loops of reduce.py: edge collapse and ambient light.
// Collapses keep one of the two original vertices, so every coarse level is
// a subset of the fine one and all of its morphs still apply. The error is
// summed over several builds at once, which keeps an old or heavy face from
// losing what the average one does not need.
#include <math.h>
#include <stdlib.h>
#include <string.h>
#define MOST 8

typedef struct { double q[10]; } Quad;
typedef struct { double cost; int a, b, stamp; } Edge;
typedef struct { int *at, n, cap; } List;

static void add(List *l, int x) {
    for (int i = 0; i < l->n; i++) if (l->at[i] == x) return;
    if (l->n == l->cap) l->at = realloc(l->at, sizeof(int) * (l->cap = l->cap ? 2 * l->cap : 8));
    l->at[l->n++] = x;
}
static void plane(Quad *q, const double *n, double d, double w) {
    double v[4] = { n[0], n[1], n[2], d };
    int k = 0;
    for (int i = 0; i < 4; i++) for (int j = i; j < 4; j++) q->q[k++] += w * v[i] * v[j];
}
static double error(const Quad *q, const double *p) {
    double v[4] = { p[0], p[1], p[2], 1 }, e = 0;
    int k = 0;
    for (int i = 0; i < 4; i++) for (int j = i; j < 4; j++) e += (i == j ? 1 : 2) * q->q[k++] * v[i] * v[j];
    return e;
}
static void cross(const double *a, const double *b, const double *c, double *n) {
    double u[3], v[3];
    for (int i = 0; i < 3; i++) { u[i] = b[i] - a[i]; v[i] = c[i] - a[i]; }
    n[0] = u[1] * v[2] - u[2] * v[1]; n[1] = u[2] * v[0] - u[0] * v[2]; n[2] = u[0] * v[1] - u[1] * v[0];
}

static Edge *heap; static int size, room;
static void push(Edge e) {
    if (size == room) heap = realloc(heap, sizeof(Edge) * (room = room ? 2 * room : 1024));
    int i = size++;
    while (i && heap[(i - 1) / 2].cost > e.cost) { heap[i] = heap[(i - 1) / 2]; i = (i - 1) / 2; }
    heap[i] = e;
}
static Edge pop(void) {
    Edge top = heap[0], e = heap[--size];
    int i = 0;
    for (;;) {
        int c = 2 * i + 1;
        if (c >= size) break;
        if (c + 1 < size && heap[c + 1].cost < heap[c].cost) c++;
        if (heap[c].cost >= e.cost) break;
        heap[i] = heap[c]; i = c;
    }
    heap[i] = e;
    return top;
}

static int states, verts;
static const double *P;
static Quad *Q;
static int *stamp;
static const double *weight;
static const unsigned char *lock;
static double price(int from, int to) {
    double e = 0;
    for (int s = 0; s < states; s++) {
        const double *a = P + 3 * (s * verts + from), *b = P + 3 * (s * verts + to);
        double d = 0;
        for (int i = 0; i < 3; i++) d += (a[i] - b[i]) * (a[i] - b[i]);
        e += error(Q + s * verts + from, b) + error(Q + s * verts + to, b) + 1e-4 * d * d;
    }
    return e * weight[from];
}
static void offer(int a, int b) {
    // lock: 0 free, 1 only along the same border, 2 never moves.
    int ab = lock[a] == 0 || (lock[a] == 1 && lock[b] >= 1), ba = lock[b] == 0 || (lock[b] == 1 && lock[a] >= 1);
    double x = ab ? price(a, b) : 1e300, y = ba ? price(b, a) : 1e300;
    if (x >= 1e300 && y >= 1e300) return;
    Edge e = x <= y ? (Edge){ x, a, b, 0 } : (Edge){ y, b, a, 0 };
    e.stamp = stamp[a] + stamp[b];
    push(e);
}

// Returns the number of triangles left in t, which holds vertex numbers.
int collapse(const double *points, int builds, int nv, int *t, int nt, const double *w, const unsigned char *locks, int target) {
    P = points; states = builds; verts = nv; weight = w; lock = locks;
    Q = calloc((size_t)builds * nv, sizeof(Quad)); stamp = calloc(nv, sizeof(int)); size = 0;
    List *near = calloc(nv, sizeof(List));
    char *gone = calloc(nt, 1);
    int left = nt;
    for (int f = 0; f < nt; f++) {
        for (int i = 0; i < 3; i++) add(near + t[3 * f + i], f);
        for (int s = 0; s < builds; s++) {
            const double *a = P + 3 * (s * nv + t[3 * f]), *b = P + 3 * (s * nv + t[3 * f + 1]), *c = P + 3 * (s * nv + t[3 * f + 2]);
            double n[3]; cross(a, b, c, n);
            double len = sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
            if (len < 1e-14) continue;
            for (int i = 0; i < 3; i++) n[i] /= len;
            double d = -(n[0] * a[0] + n[1] * a[1] + n[2] * a[2]);
            for (int i = 0; i < 3; i++) plane(Q + s * nv + t[3 * f + i], n, d, len);
        }
    }
    // A border keeps its outline: add a plane standing on every open edge.
    for (int f = 0; f < nt; f++) for (int i = 0; i < 3; i++) {
        int a = t[3 * f + i], b = t[3 * f + (i + 1) % 3], shared = 0;
        for (int k = 0; k < near[a].n; k++) { int g = near[a].at[k]; if (g != f) for (int j = 0; j < 3; j++) if (t[3 * g + j] == b) shared = 1; }
        if (!shared) for (int s = 0; s < builds; s++) {
            const double *p = P + 3 * (s * nv + a), *q = P + 3 * (s * nv + b);
            double n[3], m[3], e[3];
            cross(P + 3 * (s * nv + t[3 * f]), P + 3 * (s * nv + t[3 * f + 1]), P + 3 * (s * nv + t[3 * f + 2]), n);
            for (int k = 0; k < 3; k++) e[k] = q[k] - p[k];
            m[0] = e[1] * n[2] - e[2] * n[1]; m[1] = e[2] * n[0] - e[0] * n[2]; m[2] = e[0] * n[1] - e[1] * n[0];
            double len = sqrt(m[0] * m[0] + m[1] * m[1] + m[2] * m[2]);
            if (len < 1e-18) continue;
            for (int k = 0; k < 3; k++) m[k] /= len;
            double l2 = e[0] * e[0] + e[1] * e[1] + e[2] * e[2], d = -(m[0] * p[0] + m[1] * p[1] + m[2] * p[2]);
            plane(Q + s * nv + a, m, d, 3 * l2); plane(Q + s * nv + b, m, d, 3 * l2);
        }
        if (a < b || !shared) offer(a, b);
    }
    while (left > target && size) {
        Edge e = pop();
        int a = e.a, b = e.b;
        if (stamp[a] < 0 || stamp[b] < 0 || e.stamp != stamp[a] + stamp[b]) continue;
        // The two may share exactly the corners of the faces between them.
        int common = 0, between = 0, bad = 0;
        List ring = { 0 };
        for (int k = 0; k < near[b].n; k++) if (!gone[near[b].at[k]]) for (int j = 0; j < 3; j++) if (t[3 * near[b].at[k] + j] != b) add(&ring, t[3 * near[b].at[k] + j]);
        List mine = { 0 };
        for (int k = 0; k < near[a].n; k++) { int f = near[a].at[k]; if (gone[f]) continue; int has = 0; for (int j = 0; j < 3; j++) { int v = t[3 * f + j]; if (v == b) has = 1; if (v != a) add(&mine, v); } between += has; }
        for (int i = 0; i < mine.n; i++) for (int j = 0; j < ring.n; j++) if (mine.at[i] == ring.at[j]) common++;
        if (common != between) bad = 1;
        for (int k = 0; k < near[a].n && !bad; k++) {
            int f = near[a].at[k]; if (gone[f]) continue;
            int has = 0; for (int j = 0; j < 3; j++) if (t[3 * f + j] == b) has = 1;
            if (has) continue;
            for (int s = 0; s < builds && !bad; s++) {
                const double *was[3], *now[3];
                for (int j = 0; j < 3; j++) { was[j] = P + 3 * (s * nv + t[3 * f + j]); now[j] = t[3 * f + j] == a ? P + 3 * (s * nv + b) : was[j]; }
                double n[3], m[3]; cross(was[0], was[1], was[2], n); cross(now[0], now[1], now[2], m);
                double nn = sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]), mm = sqrt(m[0] * m[0] + m[1] * m[1] + m[2] * m[2]);
                if (n[0] * m[0] + n[1] * m[1] + n[2] * m[2] < .35 * nn * mm || mm < 1e-9) bad = 1;
            }
        }
        free(mine.at); free(ring.at);
        if (bad) { continue; }
        for (int k = 0; k < near[a].n; k++) {
            int f = near[a].at[k]; if (gone[f]) continue;
            int has = 0; for (int j = 0; j < 3; j++) if (t[3 * f + j] == b) has = 1;
            if (has) { gone[f] = 1; left--; continue; }
            for (int j = 0; j < 3; j++) if (t[3 * f + j] == a) t[3 * f + j] = b;
            add(near + b, f);
        }
        for (int s = 0; s < builds; s++) for (int i = 0; i < 10; i++) Q[s * nv + b].q[i] += Q[s * nv + a].q[i];
        stamp[a] = -1; stamp[b]++;
        List star = { 0 };
        for (int k = 0; k < near[b].n; k++) if (!gone[near[b].at[k]]) for (int j = 0; j < 3; j++) if (t[3 * near[b].at[k] + j] != b) add(&star, t[3 * near[b].at[k] + j]);
        for (int i = 0; i < star.n; i++) offer(b, star.at[i]);
        free(star.at);
    }
    int out = 0;
    for (int f = 0; f < nt; f++) if (!gone[f]) { memmove(t + 3 * out, t + 3 * f, 3 * sizeof(int)); out++; }
    for (int i = 0; i < nv; i++) free(near[i].at);
    free(near); free(gone); free(Q); free(stamp);
    return out;
}

typedef struct { float lo[3], hi[3]; int first, count, right; } Node;
static Node *nodes; static int used; static int *order; static const float *V; static const int *F; static float *mid;
static int axis;
static int byAxis(const void *a, const void *b) { float d = mid[3 * *(const int *)a + axis] - mid[3 * *(const int *)b + axis]; return d < 0 ? -1 : d > 0; }
static int build(int first, int count) {
    int me = used++;
    Node n = { { 1e9, 1e9, 1e9 }, { -1e9, -1e9, -1e9 }, first, count, 0 };
    for (int i = first; i < first + count; i++) for (int j = 0; j < 3; j++) for (int k = 0; k < 3; k++) {
        float x = V[3 * F[3 * order[i] + j] + k]; n.lo[k] = fminf(n.lo[k], x); n.hi[k] = fmaxf(n.hi[k], x); }
    if (count > 4) {
        axis = 0; for (int k = 1; k < 3; k++) if (n.hi[k] - n.lo[k] > n.hi[axis] - n.lo[axis]) axis = k;
        qsort(order + first, count, sizeof(int), byAxis);
        n.count = 0; nodes[me] = n; build(first, count / 2); n.right = build(first + count / 2, count - count / 2);
    }
    nodes[me] = n; return me;
}
static int hits(const float *o, const float *d, float far) {
    int stack[64], top = 0; stack[top++] = 0;
    while (top) {
        Node *n = nodes + stack[--top]; float lo = 0, hi = far;
        for (int k = 0; k < 3; k++) { float i = 1 / (fabsf(d[k]) < 1e-9f ? 1e-9f : d[k]), a = (n->lo[k] - o[k]) * i, b = (n->hi[k] - o[k]) * i; lo = fmaxf(lo, fminf(a, b)); hi = fminf(hi, fmaxf(a, b)); }
        if (lo > hi) continue;
        if (!n->count) { stack[top++] = (int)(n - nodes) + 1; stack[top++] = n->right; continue; }
        for (int i = n->first; i < n->first + n->count; i++) {
            const float *a = V + 3 * F[3 * order[i]], *b = V + 3 * F[3 * order[i] + 1], *c = V + 3 * F[3 * order[i] + 2];
            float u[3], v[3], p[3], t[3], q[3];
            for (int k = 0; k < 3; k++) { u[k] = b[k] - a[k]; v[k] = c[k] - a[k]; t[k] = o[k] - a[k]; }
            p[0] = d[1] * v[2] - d[2] * v[1]; p[1] = d[2] * v[0] - d[0] * v[2]; p[2] = d[0] * v[1] - d[1] * v[0];
            float det = u[0] * p[0] + u[1] * p[1] + u[2] * p[2]; if (fabsf(det) < 1e-14f) continue;
            float s = (t[0] * p[0] + t[1] * p[1] + t[2] * p[2]) / det; if (s < 0 || s > 1) continue;
            q[0] = t[1] * u[2] - t[2] * u[1]; q[1] = t[2] * u[0] - t[0] * u[2]; q[2] = t[0] * u[1] - t[1] * u[0];
            float w = (d[0] * q[0] + d[1] * q[1] + d[2] * q[2]) / det; if (w < 0 || s + w > 1) continue;
            float r = (v[0] * q[0] + v[1] * q[1] + v[2] * q[2]) / det; if (r > 1e-5f && r < far) return 1;
        }
    }
    return 0;
}
// Cosine-weighted share of the sky each point sees within reach.
void light(const float *v, const int *f, int nf, const float *p, const float *n, int np, int rays, float reach, float lift, float *out) {
    V = v; F = f; used = 0; nodes = malloc(sizeof(Node) * 2 * nf); order = malloc(4 * nf); mid = malloc(12 * nf);
    for (int i = 0; i < nf; i++) { order[i] = i; for (int k = 0; k < 3; k++) mid[3 * i + k] = v[3 * f[3 * i] + k] + v[3 * f[3 * i + 1] + k] + v[3 * f[3 * i + 2] + k]; }
    build(0, nf);
    for (int i = 0; i < np; i++) {
        const float *m = n + 3 * i; float a[3] = { fabsf(m[0]) < .8f, fabsf(m[0]) >= .8f, 0 }, x[3], y[3], o[3];
        x[0] = a[1] * m[2] - a[2] * m[1]; x[1] = a[2] * m[0] - a[0] * m[2]; x[2] = a[0] * m[1] - a[1] * m[0];
        float l = sqrtf(x[0] * x[0] + x[1] * x[1] + x[2] * x[2]); for (int k = 0; k < 3; k++) x[k] /= l;
        y[0] = m[1] * x[2] - m[2] * x[1]; y[1] = m[2] * x[0] - m[0] * x[2]; y[2] = m[0] * x[1] - m[1] * x[0];
        int open = 0;
        for (int k = 0; k < 3; k++) o[k] = p[3 * i + k] + m[k] * lift;
        for (int r = 0; r < rays; r++) {
            float u = (r + .5f) / rays, g = r * 2.39996323f, s = sqrtf(u), c = sqrtf(1 - u), d[3];
            for (int k = 0; k < 3; k++) d[k] = x[k] * s * cosf(g) + y[k] * s * sinf(g) + m[k] * c;
            open += !hits(o, d, reach);
        }
        out[i] = (float)open / rays;
    }
    free(nodes); free(order); free(mid);
}
