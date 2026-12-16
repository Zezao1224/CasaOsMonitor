// Layout editável da grade de widgets (ordem e tamanho), salvo no localStorage deste navegador.
//
// O Blazor desenha os widgets sempre na mesma ordem; aqui só mexemos em estilos dos .widget
// (order, grid-column, height), que o Blazor não controla. Assim a página continua
// atualizando a cada 5 s sem desfazer o layout.
//
// Cada .widget tem data-widget="id" e data-title="nome no menu + Widget". Padrões quando a pessoa não mudou o tamanho:
//   data-full     → ocupa a linha inteira
//   data-fill-row → ocupa o que sobrar da linha onde caiu (Spotify)
//   nenhum        → uma coluna
(() => {
    const KEY = "casaosmon.layout.v1";
    const HANDLE = 22; // px do canto inferior direito que servem para redimensionar

    let state = load();
    let busy = null; // arrasto ou redimensionamento em andamento

    function load() {
        try {
            const s = JSON.parse(localStorage.getItem(KEY));
            if (s?.order && s?.sizes) return { hidden: [], ...s };
        } catch { }
        return { order: [], sizes: {}, hidden: [] }; // hidden = widgets que a pessoa tirou do painel
    }

    const save = () => localStorage.setItem(KEY, JSON.stringify(state));
    const grid = () => document.querySelector("[data-layout]");
    const widgets = () => [...grid().children].filter(el => el.dataset.widget);
    const idsOnScreen = () => widgets().sort((a, b) => a.style.order - b.style.order).map(w => w.dataset.widget);
    const inside = (r, x, y) => x >= r.left && x <= r.right && y >= r.top && y <= r.bottom;

    function columns() {
        const cs = getComputedStyle(grid());
        const cols = cs.gridTemplateColumns.split(" ");
        return { count: cols.length, width: parseFloat(cols[0]), gap: parseFloat(cs.columnGap) };
    }

    function apply() {
        if (!grid()) return;
        const cols = columns();

        // Ordem salva primeiro; widgets novos (ex.: um disco a mais) entram no fim.
        const order = state.order.filter(id => widgets().some(w => w.dataset.widget === id));
        widgets().forEach(w => order.includes(w.dataset.widget) || order.push(w.dataset.widget));

        for (const w of widgets()) {
            const size = state.sizes[w.dataset.widget] || {};
            w.style.order = order.indexOf(w.dataset.widget);
            w.style.display = state.hidden.includes(w.dataset.widget) ? "none" : "";
            w.style.height = size.height ? `${size.height}px` : "";
            w.classList.toggle("widget-sized", !!size.height);
            w.style.gridColumn = size.span ? `span ${Math.min(size.span, cols.count)}`
                : w.hasAttribute("data-full") ? "1 / -1" : "";
        }

        // Depois dos outros, porque depende de onde eles caíram.
        for (const w of widgets().filter(w => w.hasAttribute("data-fill-row") && !state.sizes[w.dataset.widget]?.span)) {
            const offset = w.getBoundingClientRect().left - grid().getBoundingClientRect().left;
            const span = cols.count - Math.round(offset / (cols.width + cols.gap));
            if (span > 1) w.style.gridColumn = `span ${span}`;
        }
    }

    // ---------- botões "Editar layout", "+ Widget", × e "Restaurar padrão" ----------

    document.addEventListener("click", e => {
        const button = e.target.closest("[data-layout-action]");
        const action = button?.dataset.layoutAction;
        if (action === "toggle") document.documentElement.classList.toggle("layout-editing");
        if (action === "menu") fillMenu();
        if (action === "remove") {
            state.hidden.push(button.closest("[data-widget]").dataset.widget);
            save();
            apply();
        }
        if (action === "add") {
            state.hidden = state.hidden.filter(id => id !== button.dataset.id);
            save();
            apply();
            button.closest("details").open = false;
        }
        if (action === "reset" && confirm("Voltar todos os widgets, a ordem e os tamanhos originais?")) {
            state = { order: [], sizes: {}, hidden: [] };
            save();
            apply();
        }
    });

    // Lista no menu "+ Widget" os widgets que estão fora do painel.
    function fillMenu() {
        const list = document.querySelector("[data-widget-menu]");
        list.replaceChildren(...widgets().filter(w => state.hidden.includes(w.dataset.widget)).map(w => {
            const b = document.createElement("button");
            b.type = "button";
            b.dataset.layoutAction = "add";
            b.dataset.id = w.dataset.widget;
            b.textContent = w.dataset.title;
            return b;
        }));
        if (!list.children.length) list.textContent = "Todos os widgets já estão no painel.";
    }

    // ---------- arrastar e redimensionar ----------

    document.addEventListener("pointerdown", e => {
        const w = e.target.closest("[data-widget]");
        if (!w || busy || e.button !== 0 || e.target.closest("[data-layout-action]") || !document.documentElement.classList.contains("layout-editing")) return;
        e.preventDefault();
        w.setPointerCapture(e.pointerId);
        const r = w.getBoundingClientRect();
        const onHandle = e.clientX > r.right - HANDLE && e.clientY > r.bottom - HANDLE;
        busy = onHandle ? resize(w, e) : drag(w, e);
    });
    document.addEventListener("pointermove", e => busy?.move(e));
    document.addEventListener("pointerup", () => busy?.end());
    document.addEventListener("pointercancel", () => busy?.end());

    function drag(w, e) {
        const r = w.getBoundingClientRect();
        const grabX = e.clientX - r.left, grabY = e.clientY - r.top;
        let lastTarget = null;
        w.classList.add("widget-dragging");

        return {
            move(ev) {
                // Rola a página quando o ponteiro chega perto da borda.
                if (ev.clientY < 40) scrollBy(0, -14);
                else if (ev.clientY > innerHeight - 40) scrollBy(0, 14);

                // Ao entrar em outro widget, toma o lugar dele. Só ao entrar: senão os dois trocariam sem parar.
                const target = widgets().find(o => o !== w && inside(o.getBoundingClientRect(), ev.clientX, ev.clientY));
                if (target && target !== lastTarget) {
                    const ids = idsOnScreen().filter(id => id !== w.dataset.widget);
                    ids.splice(idsOnScreen().indexOf(target.dataset.widget), 0, w.dataset.widget);
                    state.order = ids;
                    apply();
                }
                lastTarget = target;

                // Segue o ponteiro com transform, a partir de onde a grade o colocou.
                w.style.transform = "";
                const natural = w.getBoundingClientRect();
                w.style.transform = `translate(${ev.clientX - grabX - natural.left}px, ${ev.clientY - grabY - natural.top}px)`;
            },
            end() {
                w.classList.remove("widget-dragging");
                w.style.transform = "";
                save();
                busy = null;
            },
        };
    }

    function resize(w, e) {
        const cols = columns();
        const id = w.dataset.widget;
        const r = w.getBoundingClientRect();
        const before = state.sizes[id] || {};

        return {
            move(ev) {
                const dx = ev.clientX - e.clientX, dy = ev.clientY - e.clientY;
                const span = Math.round((r.width + dx + cols.gap) / (cols.width + cols.gap));
                state.sizes[id] = { ...before, span: Math.min(cols.count, Math.max(1, span)) };
                // A altura só fica fixa se a pessoa puxou para cima/baixo de verdade.
                if (before.height || Math.abs(dy) > 6) state.sizes[id].height = Math.max(90, Math.round(r.height + dy));
                apply();
            },
            end() {
                save();
                busy = null;
            },
        };
    }

    // ---------- quando refazer a conta ----------

    addEventListener("resize", apply);
    // O Blazor cria a grade depois da primeira leitura e adiciona widgets (NAS, containers) depois.
    // apply() só muda atributos de estilo, então não dispara o observer de novo.
    new MutationObserver(apply).observe(document.documentElement, { childList: true, subtree: true });
    apply();
})();
