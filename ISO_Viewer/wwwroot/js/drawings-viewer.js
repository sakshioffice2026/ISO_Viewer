import * as THREE from 'three';

const FONTS = ['/lib/dxf-viewer/fonts/Roboto-LightItalic.ttf']; const container = document.getElementById('dxfContainer');
const message = document.getElementById('dxfMessage');
const toolbar = document.getElementById('dxfToolbar');
const title = document.getElementById('dxfTitle');
const downloadLink = document.getElementById('lnkDxfDownload');
const btnZoomIn = document.getElementById('btnDxfZoomIn');
const btnZoomOut = document.getElementById('btnDxfZoomOut');
const btnFit = document.getElementById('btnDxfFit');

let viewer = null;
let loadToken = 0;

async function ensureViewer() {
    if (viewer) return viewer;

    const { DxfViewer } = await import('dxf-viewer');
    viewer = new DxfViewer(container, {
        autoResize: true,
        clearColor: new THREE.Color(0xffffff),
        colorCorrection: true,
        blackWhiteInversion: false
    });
    return viewer;
}

function setMessage(text) {
    message.textContent = text;
    message.hidden = false;
}

export function showDxfMessage(text) {
    loadToken++;
    if (viewer) viewer.Clear();
    toolbar.hidden = true;
    setMessage(text);
}

export async function openDrawing(drawing) {
    const token = ++loadToken;
    const url = '/' + encodeURI(drawing.dxfPath.replace(/^\/+/, ''));

    title.textContent = drawing.dwgNumber + (drawing.title ? ' - ' + drawing.title : '');
    downloadLink.href = url;
    downloadLink.download = url.split('/').pop();
    toolbar.hidden = false;
    setMessage('Loading drawing...');

    try {
        const dxf = await ensureViewer();
        await dxf.Load({ url: url, fonts: FONTS });
        if (token !== loadToken) return;
        message.hidden = true;
    } catch {
        if (token !== loadToken) return;
        showDxfMessage('Could not open the DXF file for ' + drawing.dwgNumber + '.');
    }
}

function fitView() {
    if (!viewer) return;
    const bounds = viewer.GetBounds();
    const origin = viewer.GetOrigin();
    if (!bounds) return;
    viewer.FitView(
        bounds.minX - origin.x,
        bounds.maxX - origin.x,
        bounds.minY - origin.y,
        bounds.maxY - origin.y
    );
}

function zoomBy(factor) {
    if (!viewer) return;
    const camera = viewer.GetCamera();
    const width = (camera.right - camera.left) / camera.zoom;
    viewer.SetView({ x: camera.position.x, y: camera.position.y }, width / factor);
}

export function initDrawingViewer() {
    btnZoomIn.addEventListener('click', () => zoomBy(1.4));
    btnZoomOut.addEventListener('click', () => zoomBy(1 / 1.4));
    btnFit.addEventListener('click', fitView);

    const btnFull = document.getElementById('btnDxfFull');
    const panel = container.closest('.dxf-panel');
    const stage = container.parentElement;

    function layoutStage(on) {
        if (on) {
            const barHeight = toolbar.hidden ? 0 : toolbar.offsetHeight;
            stage.style.flex = '0 0 auto';
            stage.style.width = panel.clientWidth + 'px';
            stage.style.height = Math.max(panel.clientHeight - barHeight, 0) + 'px';
        } else {
            stage.style.flex = '';
            stage.style.width = '';
            stage.style.height = '';
        }
    }

    function refit() {
        if (viewer && container.clientWidth > 0 && container.clientHeight > 0) {
            viewer.SetSize(container.clientWidth, container.clientHeight);
            fitView();
        }
    }

    function setFullScreen(on) {
        panel.classList.toggle('full', on);
        btnFull.textContent = on ? 'Exit full screen' : 'Full screen';
        layoutStage(on);

        requestAnimationFrame(() => requestAnimationFrame(refit));
        setTimeout(refit, 200);
    }

    btnFull.addEventListener('click', () => setFullScreen(!panel.classList.contains('full')));

    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape' && panel.classList.contains('full')) setFullScreen(false);
    });

    window.addEventListener('resize', () => {
        if (!panel.classList.contains('full')) return;
        layoutStage(true);
        refit();
    });
}