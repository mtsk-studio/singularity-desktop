"""Optional isolated test for the shipped WebView fallback. Needs Playwright Chromium on Windows."""
import os
from pathlib import Path

from playwright.sync_api import sync_playwright


def check():
    wallpaper = Path(__file__).resolve().parents[1] / "SingularityDesktop/WebWallpaper/index-v18-devour.html"
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"), args=["--enable-gpu", "--use-angle=d3d11"])
        page = browser.new_page(viewport={"width": 960, "height": 540})
        errors = []
        page.on("pageerror", lambda error: errors.append(str(error)))
        page.add_init_script("""window.chrome=window.chrome||{};
            window.chrome.webview={addEventListener(){},postMessage(){}};""")
        page.goto(wallpaper.as_uri(), wait_until="domcontentloaded")
        page.set_default_timeout(15000)
        page.evaluate("""() => {
            window.countLayers = () => ['stars','orbit-stars','space-env','space-rocks'].map(id=>{
                const c=document.getElementById(id);
                const p=c.getContext('2d').getImageData(0,0,c.width,c.height).data;
                let count=0;
                for(let j=3;j<p.length;j+=4) if(p[j])count++;
                return count;
            });
            applyState({...s,renderer:'video',stars:8500,orbitStars:true,realisticSpace:true,
                spaceDust:75,spaceDebris:true,debrisDensity:100,debrisDrift:0,renderFps:30,
                holeEnabled:true,palette:'violet',style:'edge',size:40});
        }""")
        page.wait_for_function("() => !starInFlight && countLayers().every(Boolean)")
        before = page.evaluate("countLayers()")
        cleared = page.evaluate("""() => {
            for(const id of ['stars','space-env','space-rocks']){
                const c=document.getElementById(id);
                c.getContext('2d').clearRect(0,0,c.width,c.height);
            }
            return countLayers();
        }""")
        assert cleared[0] == cleared[2] == cleared[3] == 0 and cleared[1] > 0
        page.evaluate("document.getElementById('stars').dispatchEvent(new Event('contextrestored'))")
        page.wait_for_function("() => countLayers().every(Boolean)")
        restored = page.evaluate("countLayers()")
        assert restored[0] == before[0] and restored[2:] == before[2:]
        print("Distant, orbital, nebula and debris pixels", before, cleared, restored)
        page.evaluate("""() => {
            applyState({...s,renderPaused:true});
            starsCanvas.width=starsCanvas.width;
            applyState({...s,renderPaused:false});
        }""")
        page.wait_for_function("n => countLayers()[0]===n", arg=before[0])
        page.evaluate("applyState({...s,style:'top',stars:6000,palette:'aurora'})")
        page.wait_for_function("() => !starScheduled && !starInFlight && countLayers().every(Boolean)")
        # Check stale worker replies, zero-count transitions, environment-only
        # mode, sizing and a lost backing store in both views.
        for step in range(16):
            if step % 4 == 0:
                page.set_viewport_size({"width": 960 + step * 5, "height": 540 + step * 3})
            page.evaluate("""step => {
                applyState({...s,style:step%2?'edge':'top',stars:0,spaceDebris:false});
                applyState({...s,stars:5500+step,holeEnabled:false,batteryRestricted:true});
                applyState({...s,holeEnabled:true,batteryRestricted:false,spaceDebris:true,
                    stars:7500+step,rotation:step*11,discSpan:100+step,renderPaused:false});
            }""", step)
            page.wait_for_function("""() => !starScheduled && !starInFlight &&
                starsCanvas.width===innerWidth && countLayers().every(Boolean)""")
            expected = page.evaluate("countLayers()")
            page.evaluate("""step => {
                for (const c of [starsCanvas,environmentCanvas,rockCanvas,orbitCanvas]) {
                    c.width=c.width;
                }
                if(step%4===0) window.dispatchEvent(new Event('pageshow'));
                if(step%4===1) {
                    applyState({...s,renderPaused:true});
                    applyState({...s,renderPaused:false});
                }
                if(step%4===2) rockCanvas.dispatchEvent(new Event('contextrestored'));
                if(step%4===3) {
                   lastEnvironmentFrame=performance.now()-3000;
                   checkStarWorker(performance.now());
                }
            }""", step)
            page.wait_for_function("""() => !environmentRestorePending && !starScheduled &&
                !starInFlight && countLayers().every(Boolean)""")
            observed = page.evaluate("countLayers()")
            assert observed[0] == expected[0], (step, expected, observed)
        print("Restored 16 consecutive view, canvas and policy changes")
        # Simulate content eviction without a context-restored event. Only the
        # animated orbital layer survives. No settings or focus events are sent.
        page.evaluate("""() => {
            for (const layer of [starsCanvas,environmentCanvas,rockCanvas])
                layer.getContext('2d').clearRect(0,0,layer.width,layer.height);
        }""")
        page.wait_for_function("() => countLayers().every(Boolean)", polling=300, timeout=12000)
        assert page.evaluate("countLayers()[0]") == observed[0]
        print("Recovered silent eviction without a visibility, settings or context event")
        result = page.evaluate("""async () => {
            const test = new GravityRenderer(document.createElement('canvas'),()=>{});
            try {
                for(const [style,quality,palette] of [['edge','720p','violet'],['top','1080p','aurora']]){
                    const count=test.completedFrames;
                    const deadline=performance.now()+12000;
                    while(test.completedFrames===count){
                        if(performance.now()>deadline || !test.render({style,quality,palette,time:1.3},960,540))
                            throw Error('WebGL frame stalled');
                        await new Promise(r=>setTimeout(r,16));
                    }
                    if(test.orbits.size!==1)throw Error('Old orbit texture retained');
                }
                return [test.adapter,test.completedFrames];
            } finally {test.dispose()}
        }""")
        print("Completed GPU views", result)
        assert not errors, errors
        browser.close()


if __name__ == "__main__":
    check()
