// The browser design editor, used by customers (templates and blank canvases) and by the admin (templates).
// The canvas works in logical units with the long side at 1200, so one saved file means the same at any zoom.
(() => {
    const config = JSON.parse(document.getElementById('studio-config').textContent);
    const LOGICAL_LONG_SIDE = 1200;
    const PRINT_DPI = 300;
    const PRINT_MAX_LONG_SIDE = 6000;
    const PREVIEW_LONG_SIDE = 1000;
    const EXTRA_PROPS = ['layerName'];
    const HISTORY_LIMIT = 50;

    const inches = value => config.unit === 'mm' ? value / 25.4 : config.unit === 'cm' ? value / 2.54 : value;
    const widthInches = inches(config.width);
    const heightInches = inches(config.height);
    const logicalScale = LOGICAL_LONG_SIDE / Math.max(config.width, config.height);
    const WIDTH = Math.round(config.width * logicalScale);
    const HEIGHT = Math.round(config.height * logicalScale);

    const $ = id => document.getElementById(id);
    const token = $('antiforgery').value;

    const canvas = new fabric.Canvas('design-canvas', {
        width: WIDTH,
        height: HEIGHT,
        backgroundColor: '#ffffff',
        preserveObjectStacking: true,
        stopContextMenu: true
    });
    fabric.Object.prototype.set({ transparentCorners: false, cornerColor: '#C8281C', borderColor: '#1A4E9E', cornerSize: 12, cornerStyle: 'circle', touchCornerSize: 28 });

    const state = {
        designId: config.designId,
        side: 'front',
        sides: { front: null, back: null },
        history: { front: { stack: [], index: -1 }, back: { stack: [], index: -1 } },
        initial: null,
        clipboard: null,
        zoom: 1,
        loading: false,
        dirty: false,
        crop: null
    };

    // ---------- Saved file format ----------

    const emptySide = () => ({ version: fabric.version, objects: [], background: '#ffffff' });

    const parseEnvelope = json => {
        if (!json) return { front: emptySide(), back: emptySide() };
        const data = JSON.parse(json);
        return { front: data.front || emptySide(), back: data.back || emptySide(), width: data.width, height: data.height };
    };

    // The server only accepts site-relative image paths, so the page's own address is removed.
    const relativeSources = key => (name, value) => {
        if (name === 'src' && typeof value === 'string' && value.startsWith(key)) return value.slice(key.length);
        return value;
    };

    const currentSideJson = () => canvas.toJSON(EXTRA_PROPS);

    const envelope = () => {
        state.sides[state.side] = currentSideJson();
        return JSON.stringify({
            version: 1,
            width: WIDTH,
            height: HEIGHT,
            front: state.sides.front || emptySide(),
            back: config.hasBack ? (state.sides.back || emptySide()) : null
        }, relativeSources(window.location.origin));
    };

    // A template resized by the admin after it was designed is scaled to fit the new canvas.
    const fitToCanvas = (side, fromWidth, fromHeight) => {
        if (!fromWidth || !fromHeight || (fromWidth === WIDTH && fromHeight === HEIGHT)) return side;
        const scale = Math.min(WIDTH / fromWidth, HEIGHT / fromHeight);
        (side.objects || []).forEach(item => {
            item.left = (item.left || 0) * scale;
            item.top = (item.top || 0) * scale;
            item.scaleX = (item.scaleX || 1) * scale;
            item.scaleY = (item.scaleY || 1) * scale;
        });
        return side;
    };

    // ---------- Messages ----------

    let toastTimer;
    const toast = (message, isError = false) => {
        const box = $('studio-toast');
        box.textContent = message;
        box.classList.toggle('is-error', isError);
        box.hidden = false;
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => { box.hidden = true; }, isError ? 6000 : 3000);
    };

    const busy = label => {
        $('busy-label').textContent = label;
        $('studio-busy').hidden = !label;
    };

    // ---------- History ----------

    const history = () => state.history[state.side];

    const updateHistoryButtons = () => {
        $('undo').disabled = history().index <= 0;
        $('redo').disabled = history().index >= history().stack.length - 1;
    };

    const record = () => {
        if (state.loading || state.crop) return;
        const log = history();
        log.stack.length = log.index + 1;
        log.stack.push(JSON.stringify(currentSideJson()));
        if (log.stack.length > HISTORY_LIMIT) log.stack.shift();
        log.index = log.stack.length - 1;
        state.dirty = true;
        updateHistoryButtons();
        renderLayers();
    };

    const loadSide = (json, done) => {
        state.loading = true;
        canvas.discardActiveObject();
        canvas.loadFromJSON(json, () => {
            canvas.renderAll();
            state.loading = false;
            syncBackgroundInput();
            renderLayers();
            showSelection();
            if (done) done();
        });
    };

    const stepHistory = delta => {
        const log = history();
        const next = log.index + delta;
        if (next < 0 || next >= log.stack.length) return;
        log.index = next;
        state.dirty = true;
        loadSide(log.stack[next], updateHistoryButtons);
    };

    // ---------- Adding things ----------

    let layerCounter = 0;
    const nameLayer = (object, label) => {
        layerCounter += 1;
        object.layerName = object.layerName || `${label} ${layerCounter}`;
    };

    const addObject = (object, label) => {
        nameLayer(object, label);
        canvas.add(object);
        canvas.setActiveObject(object);
        object.setCoords();
        canvas.requestRenderAll();
    };

    const center = (width, height) => ({ left: (WIDTH - width) / 2, top: (HEIGHT - height) / 2 });

    const addText = () => {
        const size = Math.round(LOGICAL_LONG_SIDE / 18);
        const width = Math.round(WIDTH * 0.6);
        addObject(new fabric.Textbox('Your text here', {
            ...center(width, size),
            width,
            fontSize: size,
            fontFamily: 'Poppins',
            fill: '#161616',
            textAlign: 'center'
        }), 'Text');
        openTab('text');
    };

    const polygon = (points, size) => {
        const position = center(size, size);
        return new fabric.Polygon(points.map(([x, y]) => ({ x: x * size, y: y * size })), { ...position, fill: '#1A4E9E' });
    };

    const starPoints = () => {
        const points = [];
        for (let i = 0; i < 10; i += 1) {
            const radius = i % 2 === 0 ? 0.5 : 0.2;
            const angle = -Math.PI / 2 + i * Math.PI / 5;
            points.push([0.5 + radius * Math.cos(angle), 0.5 + radius * Math.sin(angle)]);
        }
        return points;
    };

    const addShape = kind => {
        const size = Math.round(Math.min(WIDTH, HEIGHT) * 0.3);
        const position = center(size, size);
        const shapes = {
            rect: () => [new fabric.Rect({ ...position, width: size, height: size, fill: '#1A4E9E' }), 'Rectangle'],
            circle: () => [new fabric.Circle({ ...position, radius: size / 2, fill: '#C8281C' }), 'Circle'],
            triangle: () => [new fabric.Triangle({ ...position, width: size, height: size, fill: '#F5B700' }), 'Triangle'],
            line: () => [new fabric.Line([0, 0, size * 1.5, 0], { left: (WIDTH - size * 1.5) / 2, top: HEIGHT / 2, stroke: '#161616', strokeWidth: Math.max(3, Math.round(size / 25)) }), 'Line'],
            star: () => [polygon(starPoints(), size), 'Star'],
            diamond: () => [polygon([[0.5, 0], [1, 0.5], [0.5, 1], [0, 0.5]], size), 'Diamond'],
            hexagon: () => [polygon([[0.25, 0.05], [0.75, 0.05], [1, 0.5], [0.75, 0.95], [0.25, 0.95], [0, 0.5]], size), 'Hexagon'],
            heart: () => {
                const heart = new fabric.Path('M 50 90 C 20 65 0 45 0 25 C 0 10 12 0 27 0 C 37 0 45 6 50 14 C 55 6 63 0 73 0 C 88 0 100 10 100 25 C 100 45 80 65 50 90 Z', { fill: '#C8281C' });
                heart.scaleToWidth(size);
                heart.set(position);
                return [heart, 'Heart'];
            }
        };
        const [object, label] = shapes[kind]();
        addObject(object, label);
    };

    const postForm = async (url, formData) => {
        const response = await fetch(url, { method: 'POST', body: formData, headers: { RequestVerificationToken: token } });
        const data = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(data.error || 'That did not work. Please try again.');
        return data;
    };

    const uploadImage = async file => {
        const form = new FormData();
        form.append('file', file);
        busy('Uploading…');
        try {
            return await postForm(config.urls.upload, form);
        } finally {
            busy('');
        }
    };

    const addImageFromUrl = (url, label) => new Promise((resolve, reject) => {
        fabric.Image.fromURL(url, image => {
            if (!image || !image.width) {
                reject(new Error('This image could not be loaded.'));
                return;
            }
            image.scale(Math.min(1, Math.min(WIDTH, HEIGHT) * 0.6 / Math.max(image.width, image.height)));
            image.set(center(image.getScaledWidth(), image.getScaledHeight()));
            addObject(image, label);
            resolve();
        }, { crossOrigin: 'anonymous' });
    });

    const handleImageInput = (input, label) => input.addEventListener('change', async () => {
        const file = input.files[0];
        input.value = '';
        if (!file) return;
        try {
            const asset = await uploadImage(file);
            await addImageFromUrl(asset.url, label);
            loadAssets();
        } catch (error) {
            toast(error.message, true);
        }
    });

    const loadAssets = async () => {
        if (!config.urls.assets) return;
        const response = await fetch(config.urls.assets);
        if (!response.ok) return;
        const assets = await response.json();
        $('asset-section').hidden = assets.length === 0;
        $('asset-grid').replaceChildren(...assets.map(asset => {
            const button = document.createElement('button');
            button.type = 'button';
            button.title = `Add ${asset.name}`;
            const image = new Image();
            image.src = asset.url;
            image.alt = asset.name;
            image.loading = 'lazy';
            button.append(image);
            button.addEventListener('click', () => addImageFromUrl(asset.url, 'Image').catch(error => toast(error.message, true)));
            return button;
        }));
    };

    // ---------- Background ----------

    const syncBackgroundInput = () => {
        const colour = typeof canvas.backgroundColor === 'string' && /^#[0-9a-f]{6}$/i.test(canvas.backgroundColor) ? canvas.backgroundColor : '#ffffff';
        $('background-colour').value = colour;
    };

    $('background-colour').addEventListener('input', event => {
        canvas.setBackgroundColor(event.target.value, () => canvas.requestRenderAll());
    });
    $('background-colour').addEventListener('change', record);

    $('background-upload').addEventListener('change', async event => {
        const file = event.target.files[0];
        event.target.value = '';
        if (!file) return;
        try {
            const asset = await uploadImage(file);
            fabric.Image.fromURL(asset.url, image => {
                const scale = Math.max(WIDTH / image.width, HEIGHT / image.height);
                image.set({ scaleX: scale, scaleY: scale, left: (WIDTH - image.width * scale) / 2, top: (HEIGHT - image.height * scale) / 2, originX: 'left', originY: 'top' });
                canvas.setBackgroundImage(image, () => {
                    canvas.requestRenderAll();
                    record();
                });
            }, { crossOrigin: 'anonymous' });
            loadAssets();
        } catch (error) {
            toast(error.message, true);
        }
    });

    $('remove-background').addEventListener('click', () => {
        canvas.setBackgroundImage(null, () => {
            canvas.setBackgroundColor('', () => {
                canvas.requestRenderAll();
                syncBackgroundInput();
                record();
            });
        });
    });

    // ---------- Selection and properties ----------

    const selected = () => canvas.getActiveObject();
    const selectedList = () => canvas.getActiveObjects();
    const isText = object => object && (object.type === 'textbox' || object.type === 'i-text' || object.type === 'text');

    const applyToSelection = (change, shouldRecord = true) => {
        selectedList().forEach(object => {
            change(object);
            object.setCoords();
        });
        canvas.requestRenderAll();
        if (shouldRecord) record();
    };

    const hexColour = value => {
        if (typeof value !== 'string') return '#000000';
        if (/^#[0-9a-f]{6}$/i.test(value)) return value;
        try {
            return `#${new fabric.Color(value).toHex()}`;
        } catch {
            return '#000000';
        }
    };

    const showSelection = () => {
        const object = selected();
        const text = isText(object);
        $('context-bar').hidden = !object;
        $('text-controls').classList.toggle('studio-disabled', !text);
        $('crop').disabled = !(object && object.type === 'image');

        if (object) {
            const colourKey = object.type === 'line' ? 'stroke' : 'fill';
            $('fill-colour').value = hexColour(object[colourKey]);
            $('rotation').value = Math.round(object.angle || 0);
            $('opacity').value = Math.round((object.opacity ?? 1) * 100);
            $('fill-colour').parentElement.hidden = object.type === 'image' || object.type === 'activeSelection';
        }
        if (text) {
            $('text-content').value = object.text;
            $('font-family').value = object.fontFamily;
            $('font-size').value = Math.round(object.fontSize * (object.scaleY || 1));
            $('font-colour').value = hexColour(object.fill);
            $('letter-spacing').value = object.charSpacing || 0;
            $('bold').classList.toggle('active', object.fontWeight === 'bold');
            $('italic').classList.toggle('active', object.fontStyle === 'italic');
            document.querySelectorAll('[data-align]').forEach(button => button.classList.toggle('active', button.dataset.align === object.textAlign));
        }
        document.querySelectorAll('#layer-list [data-layer]').forEach(row => {
            row.classList.toggle('active', selectedList().includes(canvas.getObjects()[Number(row.dataset.layer)]));
        });
    };

    canvas.on({
        'selection:created': showSelection,
        'selection:updated': showSelection,
        'selection:cleared': showSelection,
        'object:added': event => { if (!event.target.isCropOverlay) record(); },
        'object:removed': event => { if (!event.target.isCropOverlay) record(); },
        'object:modified': event => { if (!event.target.isCropOverlay) { record(); showSelection(); } },
        'text:changed': () => { state.dirty = true; if (isText(selected())) $('text-content').value = selected().text; },
        'text:editing:exited': record
    });

    $('text-content').addEventListener('input', event => applyToSelection(object => { if (isText(object)) object.set('text', event.target.value); }, false));
    $('text-content').addEventListener('change', record);

    // A font is drawn only once the browser has that exact weight and style, so it is fetched first.
    const loadFont = async (family, weight = 'normal', style = 'normal') => {
        try {
            await document.fonts.load(`${style} ${weight} 32px "${family}"`);
        } catch {
            // A web-safe font has nothing to load, and a failed load falls back to a similar font.
        }
    };

    const changeText = async (change, shouldRecord = true) => {
        const texts = selectedList().filter(isText);
        texts.forEach(change);
        await Promise.all(texts.map(text => loadFont(text.fontFamily, text.fontWeight, text.fontStyle)));
        // Fabric measures characters once and keeps the result, so new fonts need a fresh measurement.
        texts.forEach(text => {
            fabric.charWidthsCache[text.fontFamily] = {};
            text.initDimensions();
            text.setCoords();
        });
        canvas.requestRenderAll();
        if (shouldRecord) record();
    };

    $('font-family').addEventListener('change', event => {
        const family = event.target.value;
        changeText(text => text.set('fontFamily', family));
    });
    $('font-size').addEventListener('change', event => {
        const size = Math.min(600, Math.max(4, Number(event.target.value) || 12));
        applyToSelection(object => { if (isText(object)) object.set({ fontSize: size, scaleX: 1, scaleY: 1 }); });
    });
    $('font-colour').addEventListener('input', event => applyToSelection(object => { if (isText(object)) object.set('fill', event.target.value); }, false));
    $('font-colour').addEventListener('change', record);
    $('letter-spacing').addEventListener('input', event => applyToSelection(object => { if (isText(object)) object.set('charSpacing', Number(event.target.value)); }, false));
    $('letter-spacing').addEventListener('change', record);
    $('bold').addEventListener('click', async () => { await changeText(text => text.set('fontWeight', text.fontWeight === 'bold' ? 'normal' : 'bold')); showSelection(); });
    $('italic').addEventListener('click', async () => { await changeText(text => text.set('fontStyle', text.fontStyle === 'italic' ? 'normal' : 'italic')); showSelection(); });
    document.querySelectorAll('[data-align]').forEach(button => button.addEventListener('click', () => {
        applyToSelection(object => { if (isText(object)) object.set('textAlign', button.dataset.align); });
        showSelection();
    }));

    $('fill-colour').addEventListener('input', event => applyToSelection(object => object.set(object.type === 'line' ? 'stroke' : 'fill', event.target.value), false));
    $('fill-colour').addEventListener('change', record);
    $('rotation').addEventListener('change', event => applyToSelection(object => object.rotate(Number(event.target.value) || 0)));
    $('opacity').addEventListener('input', event => applyToSelection(object => object.set('opacity', Number(event.target.value) / 100), false));
    $('opacity').addEventListener('change', record);

    const forward = () => { selectedList().forEach(object => canvas.bringForward(object)); canvas.requestRenderAll(); record(); };
    const backward = () => { selectedList().forEach(object => canvas.sendBackwards(object)); canvas.requestRenderAll(); record(); };
    $('forward').addEventListener('click', forward);
    $('backward').addEventListener('click', backward);

    const removeSelected = () => {
        const list = selectedList();
        if (!list.length) return;
        canvas.discardActiveObject();
        state.loading = true;
        list.forEach(object => canvas.remove(object));
        state.loading = false;
        canvas.requestRenderAll();
        record();
    };
    $('delete').addEventListener('click', removeSelected);

    // ---------- Copy, paste, duplicate ----------

    const copy = () => {
        const object = selected();
        if (!object) return;
        object.clone(clone => {
            state.clipboard = clone;
            $('paste').disabled = false;
            toast('Copied');
        }, EXTRA_PROPS);
    };

    const pasteClone = (source, offset) => {
        source.clone(clone => {
            canvas.discardActiveObject();
            clone.set({ left: clone.left + offset, top: clone.top + offset, evented: true });
            state.loading = true;
            if (clone.type === 'activeSelection') {
                clone.canvas = canvas;
                clone.forEachObject(item => canvas.add(item));
                clone.setCoords();
            } else {
                canvas.add(clone);
            }
            state.loading = false;
            canvas.setActiveObject(clone);
            canvas.requestRenderAll();
            record();
            if (source === state.clipboard) state.clipboard.set({ left: state.clipboard.left + offset, top: state.clipboard.top + offset });
        }, EXTRA_PROPS);
    };

    const paste = () => { if (state.clipboard) pasteClone(state.clipboard, 24); };
    const duplicate = () => { if (selected()) pasteClone(selected(), 24); };
    $('copy').addEventListener('click', copy);
    $('paste').addEventListener('click', paste);
    $('duplicate').addEventListener('click', duplicate);

    // ---------- Crop ----------

    const startCrop = () => {
        const image = selected();
        if (!image || image.type !== 'image') return;
        const overlay = new fabric.Rect({
            left: image.left,
            top: image.top,
            originX: image.originX,
            originY: image.originY,
            width: image.width,
            height: image.height,
            scaleX: image.scaleX,
            scaleY: image.scaleY,
            angle: image.angle,
            fill: 'rgba(26, 78, 158, 0.18)',
            stroke: '#1A4E9E',
            strokeWidth: 2,
            strokeUniform: true,
            lockRotation: true,
            hasRotatingPoint: false,
            excludeFromExport: true
        });
        overlay.setControlVisible('mtr', false);
        overlay.isCropOverlay = true;
        state.crop = { image, overlay };
        image.selectable = false;
        canvas.add(overlay);
        canvas.setActiveObject(overlay);
        $('crop-actions').hidden = false;
        $('crop').hidden = true;
        toast('Drag the corners, then choose Apply crop');
    };

    const endCrop = () => {
        const { image, overlay } = state.crop;
        canvas.remove(overlay);
        image.selectable = true;
        state.crop = null;
        $('crop-actions').hidden = true;
        $('crop').hidden = false;
        canvas.setActiveObject(image);
        canvas.requestRenderAll();
    };

    const applyCrop = () => {
        const { image, overlay } = state.crop;
        // The crop box's corners, measured in the image's own pixels. This also holds for rotated images.
        const inverse = fabric.util.invertTransform(image.calcTransformMatrix());
        const corners = overlay.getCoords(true).map(point => fabric.util.transformPoint(point, inverse));
        const xs = corners.map(point => point.x + image.width / 2);
        const ys = corners.map(point => point.y + image.height / 2);
        const left = Math.max(0, Math.min(...xs));
        const top = Math.max(0, Math.min(...ys));
        const right = Math.min(image.width, Math.max(...xs));
        const bottom = Math.min(image.height, Math.max(...ys));
        if (right - left < 2 || bottom - top < 2) {
            toast('The crop area does not cover the image.', true);
            return;
        }
        const centre = overlay.getCenterPoint();
        image.set({ cropX: (image.cropX || 0) + left, cropY: (image.cropY || 0) + top, width: right - left, height: bottom - top });
        image.setPositionByOrigin(centre, 'center', 'center');
        image.setCoords();
        endCrop();
        record();
    };

    $('crop').addEventListener('click', startCrop);
    $('crop-apply').addEventListener('click', applyCrop);
    $('crop-cancel').addEventListener('click', endCrop);

    // ---------- Layers ----------

    function renderLayers() {
        const list = $('layer-list');
        const objects = canvas.getObjects().filter(object => !object.isCropOverlay);
        if (objects.length === 0) {
            const empty = document.createElement('li');
            empty.className = 'small text-muted';
            empty.textContent = 'Nothing here yet. Add text, an image or a shape.';
            list.replaceChildren(empty);
            return;
        }

        list.replaceChildren(...objects.map((object, index) => {
            const row = document.createElement('li');
            row.dataset.layer = index;
            row.classList.toggle('active', selectedList().includes(object));
            row.classList.toggle('is-hidden', object.visible === false);

            const eye = document.createElement('button');
            eye.type = 'button';
            eye.title = object.visible === false ? 'Show layer' : 'Hide layer';
            eye.setAttribute('aria-label', eye.title);
            eye.innerHTML = `<i class="bi ${object.visible === false ? 'bi-eye-slash' : 'bi-eye'}"></i>`;
            eye.addEventListener('click', () => {
                const hide = object.visible !== false;
                object.set({ visible: !hide, selectable: !hide, evented: !hide });
                if (hide && selectedList().includes(object)) canvas.discardActiveObject();
                canvas.requestRenderAll();
                record();
            });

            const name = document.createElement('input');
            name.value = object.layerName || object.type;
            name.maxLength = 40;
            name.setAttribute('aria-label', 'Layer name');
            name.addEventListener('focus', () => {
                if (object.visible !== false) {
                    canvas.setActiveObject(object);
                    canvas.requestRenderAll();
                }
            });
            name.addEventListener('change', () => {
                object.layerName = name.value.trim() || object.type;
                record();
            });

            const button = (icon, label, action) => {
                const item = document.createElement('button');
                item.type = 'button';
                item.title = label;
                item.setAttribute('aria-label', label);
                item.innerHTML = `<i class="bi ${icon}"></i>`;
                item.addEventListener('click', action);
                return item;
            };

            row.append(
                eye,
                name,
                button('bi-chevron-up', 'Bring forward', () => { canvas.bringForward(object); canvas.requestRenderAll(); record(); }),
                button('bi-chevron-down', 'Send backward', () => { canvas.sendBackwards(object); canvas.requestRenderAll(); record(); }),
                button('bi-trash', 'Delete layer', () => { canvas.remove(object); canvas.requestRenderAll(); })
            );
            return row;
        }).reverse());
    }

    // ---------- Zoom ----------

    const applyZoom = zoom => {
        state.zoom = Math.min(4, Math.max(0.05, zoom));
        canvas.setZoom(state.zoom);
        canvas.setDimensions({ width: Math.round(WIDTH * state.zoom), height: Math.round(HEIGHT * state.zoom) });
        $('zoom-label').textContent = `${Math.round(state.zoom * 100)}%`;
    };

    const fitZoom = () => {
        const stage = $('stage');
        applyZoom(Math.min((stage.clientWidth - 32) / WIDTH, (stage.clientHeight - 32) / HEIGHT));
    };

    $('zoom-in').addEventListener('click', () => applyZoom(state.zoom * 1.2));
    $('zoom-out').addEventListener('click', () => applyZoom(state.zoom / 1.2));
    $('zoom-fit').addEventListener('click', fitZoom);
    let resizeTimer;
    window.addEventListener('resize', () => {
        clearTimeout(resizeTimer);
        resizeTimer = setTimeout(fitZoom, 150);
    });

    // ---------- Rendering files ----------

    const sideJson = side => side === state.side ? currentSideJson() : (state.sides[side] || emptySide());

    // Rendered on a separate canvas, so the on-screen zoom and any selection handles never appear in the file.
    const renderSide = (json, multiplier) => new Promise(resolve => {
        const element = document.createElement('canvas');
        const stage = new fabric.StaticCanvas(element, { width: WIDTH, height: HEIGHT, enableRetinaScaling: false });
        stage.loadFromJSON(json, () => {
            stage.renderAll();
            const output = stage.toCanvasElement(multiplier);
            output.toBlob(blob => {
                stage.dispose();
                resolve(blob);
            }, 'image/png');
        });
    });

    const renderPreviewBlob = side => renderSide(sideJson(side), PREVIEW_LONG_SIDE / LOGICAL_LONG_SIDE);

    const printMultiplier = () => {
        const target = Math.min(PRINT_MAX_LONG_SIDE, Math.max(widthInches, heightInches) * PRINT_DPI);
        return Math.max(1, target / LOGICAL_LONG_SIDE);
    };

    const designName = () => $('design-name').value.trim();

    // ---------- Save, check, submit ----------

    const save = async ({ quiet = false } = {}) => {
        const name = designName();
        if (!name) {
            toast('Please give your design a name.', true);
            $('design-name').focus();
            throw new Error('Please give your design a name.');
        }

        const form = new FormData();
        form.append('id', state.designId);
        if (config.templateId) form.append('templateId', config.templateId);
        form.append('designName', name);
        form.append('designJson', envelope());
        form.append('preview', await renderPreviewBlob('front'), 'preview.png');
        if (config.hasBack) form.append('backPreview', await renderPreviewBlob('back'), 'back-preview.png');

        const result = await postForm(config.urls.save, form);
        state.dirty = false;
        if (result.id && !state.designId) {
            state.designId = result.id;
            if (result.editorUrl) window.history.replaceState(null, '', result.editorUrl);
        }
        if (!quiet) toast('Saved');
        return result;
    };

    const guarded = (label, action) => async () => {
        busy(label);
        try {
            await action();
        } catch (error) {
            toast(error.message, true);
        } finally {
            busy('');
        }
    };

    $('save').addEventListener('click', guarded('Saving…', () => save()));

    const preparePrint = async next => {
        if (canvas.getObjects().length === 0 && !canvas.backgroundImage && (!state.sides.back || !state.sides.back.objects?.length)) {
            throw new Error('Your design is empty. Add something first.');
        }
        await save({ quiet: true });
        const form = new FormData();
        form.append('id', state.designId);
        form.append('next', next);
        form.append('printFile', await renderSide(sideJson('front'), printMultiplier()), 'print.png');
        if (config.hasBack) form.append('backPrintFile', await renderSide(sideJson('back'), printMultiplier()), 'print-back.png');
        const result = await postForm(config.urls.print, form);
        state.dirty = false;
        window.location.href = result.url;
    };

    $('check')?.addEventListener('click', guarded('Checking your design…', () => preparePrint('check')));
    $('submit')?.addEventListener('click', guarded('Preparing your print file…', () => preparePrint('submit')));

    $('download').addEventListener('click', guarded('Preparing your preview…', async () => {
        const blob = await renderSide(sideJson(state.side), PREVIEW_LONG_SIDE / LOGICAL_LONG_SIDE);
        const link = document.createElement('a');
        link.href = URL.createObjectURL(blob);
        link.download = `${designName().replace(/[^\w -]/g, '').trim().replace(/\s+/g, '-') || 'design'}-${state.side}-preview.png`;
        link.click();
        setTimeout(() => URL.revokeObjectURL(link.href), 2000);
    }));

    $('reset').addEventListener('click', () => {
        if (!window.confirm('Reset this side to how it started? You can undo this.')) return;
        state.loading = true;
        canvas.discardActiveObject();
        canvas.loadFromJSON(state.initial[state.side], () => {
            canvas.renderAll();
            state.loading = false;
            syncBackgroundInput();
            record();
            showSelection();
        });
    });

    // ---------- Preview ----------

    // Where the artwork sits on each mockup, in percent of the image (see wwwroot/images/mockups).
    const MOCKUPS = {
        tshirt: { areas: [[36, 25, 28, 40]], blend: true },
        mug: { areas: [[20, 26, 45, 46]], blend: true },
        card: { areas: [[12, 22, 46, 46], [46, 40, 42, 42]] },
        invitation: { areas: [[30, 12, 40, 76]] },
        banner: { areas: [[10, 20, 80, 44]] },
        poster: { areas: [[32, 12, 36, 66]] },
        gift: { areas: [[33, 38, 34, 42]], blend: true },
        box: { areas: [[24, 30, 36, 40]] },
        sticker: { areas: [[27, 18, 46, 64]] },
        flat: { areas: [[28, 10, 44, 80]] }
    };

    const previewUrls = {};
    const makeImage = (url, alt, className) => {
        const image = new Image();
        image.src = url;
        image.alt = alt;
        if (className) image.className = className;
        return image;
    };

    const showPreview = kind => {
        document.querySelectorAll('[data-preview]').forEach(button => {
            button.classList.toggle('btn-dark', button.dataset.preview === kind);
            button.classList.toggle('btn-outline-dark', button.dataset.preview !== kind);
        });
        const body = $('preview-body');
        body.replaceChildren();
        body.dataset.kind = kind;

        if (kind === 'full') {
            body.append(makeImage(previewUrls[state.side], 'Your complete design', 'preview-fit'));
        } else if (kind === 'actual') {
            const note = document.createElement('p');
            note.className = 'small text-muted';
            note.textContent = `Shown at ${config.width} × ${config.height} ${config.unit === 'in' ? 'inches' : config.unit} on a standard screen. The exact size depends on your monitor.`;
            const image = makeImage(previewUrls[state.side], 'Your design at actual size', 'preview-actual');
            image.style.width = `${widthInches * 96}px`;
            image.style.height = `${heightInches * 96}px`;
            body.append(note, image);
        } else if (kind === 'sides') {
            const row = document.createElement('div');
            row.className = 'preview-sides';
            ['front', 'back'].forEach(side => {
                const figure = document.createElement('figure');
                figure.append(makeImage(previewUrls[side], `${side} of your design`, 'preview-fit'));
                const caption = document.createElement('figcaption');
                caption.textContent = side === 'front' ? 'Front' : 'Back';
                figure.append(caption);
                row.append(figure);
            });
            body.append(row);
        } else {
            const mockup = MOCKUPS[config.mockup] || MOCKUPS.flat;
            const frame = document.createElement('div');
            frame.className = 'mockup-frame';
            frame.append(makeImage(`/images/mockups/${MOCKUPS[config.mockup] ? config.mockup : 'flat'}.svg`, 'Product mockup', 'mockup-base'));
            mockup.areas.forEach(([left, top, width, height], index) => {
                const area = document.createElement('div');
                area.className = `mockup-area${mockup.blend ? ' is-blended' : ''}`;
                Object.assign(area.style, { left: `${left}%`, top: `${top}%`, width: `${width}%`, height: `${height}%` });
                const side = index === 1 && config.hasBack ? 'back' : (index === 0 ? 'front' : state.side);
                area.append(makeImage(previewUrls[side], `Your design on the product, ${side}`));
                frame.append(area);
            });
            body.append(frame);
        }
    };

    const previewModal = new bootstrap.Modal($('preview-modal'));
    document.querySelectorAll('[data-preview]').forEach(button => button.addEventListener('click', () => showPreview(button.dataset.preview)));

    $('preview').addEventListener('click', guarded('Preparing your preview…', async () => {
        for (const side of config.hasBack ? ['front', 'back'] : [state.side]) {
            if (previewUrls[side]) URL.revokeObjectURL(previewUrls[side]);
            previewUrls[side] = URL.createObjectURL(await renderPreviewBlob(side));
        }
        showPreview('full');
        previewModal.show();
    }));

    // ---------- Tabs and sides ----------

    function openTab(name) {
        document.querySelectorAll('.studio-tabs button').forEach(button => button.classList.toggle('active', button.dataset.tab === name));
        document.querySelectorAll('[data-panel]').forEach(panel => { panel.hidden = panel.dataset.panel !== name; });
        $('studio-panel').classList.add('is-open');
    }

    document.querySelectorAll('.studio-tabs button').forEach(button => button.addEventListener('click', () => {
        // On a phone, tapping the open tab again folds its panel away to give the canvas more room.
        if (button.classList.contains('active') && window.matchMedia('(max-width: 991.98px)').matches) {
            $('studio-panel').classList.toggle('is-open');
            return;
        }
        openTab(button.dataset.tab);
    }));

    document.querySelectorAll('[data-side]').forEach(button => button.addEventListener('click', () => {
        const side = button.dataset.side;
        if (side === state.side) return;
        state.sides[state.side] = currentSideJson();
        state.side = side;
        document.querySelectorAll('[data-side]').forEach(other => {
            other.classList.toggle('btn-dark', other.dataset.side === side);
            other.classList.toggle('btn-outline-dark', other.dataset.side !== side);
        });
        loadSide(state.sides[side] || emptySide(), () => {
            if (history().stack.length === 0) {
                history().stack.push(JSON.stringify(currentSideJson()));
                history().index = 0;
            }
            updateHistoryButtons();
        });
    }));

    // ---------- Buttons and keyboard ----------

    $('add-text').addEventListener('click', addText);
    document.querySelectorAll('[data-shape]').forEach(button => button.addEventListener('click', () => addShape(button.dataset.shape)));
    handleImageInput($('image-upload'), 'Image');
    handleImageInput($('logo-upload'), 'Logo');
    $('undo').addEventListener('click', () => stepHistory(-1));
    $('redo').addEventListener('click', () => stepHistory(1));

    document.addEventListener('keydown', event => {
        if (event.target.matches('input, textarea, select') || selected()?.isEditing) return;
        const command = event.ctrlKey || event.metaKey;
        const key = event.key.toLowerCase();
        if (event.key === 'Delete' || event.key === 'Backspace') {
            if (selected()) {
                event.preventDefault();
                removeSelected();
            }
        } else if (command && key === 'z') {
            event.preventDefault();
            stepHistory(event.shiftKey ? 1 : -1);
        } else if (command && key === 'y') {
            event.preventDefault();
            stepHistory(1);
        } else if (command && key === 'c') {
            copy();
        } else if (command && key === 'v') {
            paste();
        } else if (command && key === 'd') {
            event.preventDefault();
            duplicate();
        }
    });

    window.addEventListener('beforeunload', event => {
        if (state.dirty) {
            event.preventDefault();
            event.returnValue = '';
        }
    });

    // ---------- Start ----------

    const start = () => {
        const parsed = parseEnvelope(config.designJson);
        const front = fitToCanvas(parsed.front, parsed.width, parsed.height);
        const back = fitToCanvas(parsed.back, parsed.width, parsed.height);
        state.sides = { front, back };
        state.initial = { front: JSON.stringify(front), back: JSON.stringify(back) };
        layerCounter = (front.objects || []).length + (back.objects || []).length;

        fitZoom();
        loadSide(front, () => {
            history().stack = [JSON.stringify(currentSideJson())];
            history().index = 0;
            state.dirty = false;
            updateHistoryButtons();
            // My Designs links here with #submit when a draft has no print file yet.
            if (window.location.hash === '#submit') $('submit')?.click();
        });
        loadAssets();
    };

    // Saved text is drawn with its font, so the fonts must be ready before the first paint.
    const fontsUsed = new Set(['normal normal 32px "Poppins"']);
    try {
        const parsed = parseEnvelope(config.designJson);
        [...(parsed.front.objects || []), ...(parsed.back.objects || [])].forEach(item => {
            if (item.fontFamily) fontsUsed.add(`${item.fontStyle || 'normal'} ${item.fontWeight || 'normal'} 32px "${item.fontFamily}"`);
        });
    } catch {
        // A damaged design is reported when it fails to load in start().
    }
    Promise.allSettled([...fontsUsed].map(font => document.fonts.load(font))).then(start);
})();
