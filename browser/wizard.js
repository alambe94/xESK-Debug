// SPDX-License-Identifier: Apache-2.0
const $ = id => document.getElementById(id);
const val = id => $(id).value.trim();
const show = (ids, visible) => ids.split(" ").forEach(id => $(id).parentElement.hidden = !visible);
const modes = {
    m4: {demo:"TM4C1294XL - RAM blink + counter", attach:"TM4C1294XL - attach", flash:"TM4C1294XL - attach and flash"},
    m0plus: {demo:"MSPM0G3507 - RAM blink + counter", attach:"MSPM0G3507 - attach", flash:"MSPM0G3507 - attach and flash"},
    r4: {attach:"Generic - attach", iram:"IRAM load - manual reset", srst:"IRAM load - verified SRST"},
    r5: {attach:"Attach to running core / second xESK", ram:"Standalone RAM - CPU reset and load", axi:"Standalone SRAM - AXI-AP load"},
    custom: {attach:"Attach with target CFG", flash:"Attach and flash with target CFG"}
};
const bases = ["0x9D410000","0x9D412000","0x9D510000","0x9D512000"];
const root = "${workspaceFolder}";
const support = root + "/xesk-support/";
let r4 = ["0","0x80005000"], previous = "", revision = 0, current;
function requireValue(ok, message) {
    if (!ok) throw Error(message);
}
function updateControls(id) {
    const cpu = val("cpu"), k3 = cpu === "r5", generic = cpu === "r4", msp = cpu === "m0plus";
    if (cpu !== previous) {
        if (previous === "r4") r4 = [val("ap"), val("base")];
        $("mode").replaceChildren(...Object.entries(modes[cpu]).map(([v,t]) => new Option(t,v)));
        $("protocol").value = k3 || generic ? "jtag" : "swd";
        $("stop").value = generic ? "C_Entry" : "main";
        $("srst").checked = false;
        if (generic) [$("ap").value,$("base").value] = r4;
        if (msp || (previous === "m0plus" && cpu === "m4")) {
            $("lane").value = msp ? "2" : "1";
            $("rate").value = "1000";
        }
        previous = cpu;
    }
    const mode = val("mode"), tcp = val("link") === "TCP";
    show("device core", k3);
    show("ap base", generic || k3);
    show("stop", ["iram","srst","ram","axi"].includes(mode));
    show("srst", mode === "srst");
    show("elf elfPath", mode !== "demo");
    show("cfg cfgPath", cpu === "custom");
    show("host", tcp);
    show("serial", !tcp);
    $("core").disabled = k3 && mode !== "attach";
    $("protocol").disabled = k3 || msp;
    $("ap").readOnly = $("base").readOnly = k3;
    if (k3) {
        if ($("core").disabled) $("core").selectedIndex = 0;
        $("ap").value = "1";
        $("base").value = bases[$("core").selectedIndex];
    }
    if (id === "elf" || id === "cfg") $(id+"Path").value = $(id).files[0]?.name || "";
    if (["cpu","protocol",""].includes(id)) {
        const limited = cpu === "m4" && val("protocol") === "jtag";
        const rates = [100,1000,4000,7407,9800];
        if (!limited) rates.push(10000);
        const rate = val("rate") || "1000";
        $("rate").replaceChildren(...rates.map(n => new Option(n.toLocaleString("en-US"),n)));
        $("rate").value = limited && rate === "10000" ? "9800" : rate;
    }
    $("clock").textContent = val("rate") === "10000" ? (val("protocol")==="jtag" ?
        "A 10 MHz request can reach 10.101 MHz. Check your target limit." :
        "A 10 MHz SWD request gives about 9.804 MHz on SK-AM64B.") : "";
    $("hint").textContent = msp ? "MSPM0G3507 uses SWD. Target examination may reset the MCU, even on attach." :
        generic ? "Verify AP and debug base for your target. The reference values are editable." :
        k3 ? (mode==="attach" ? "Select an enabled core and its matching ELF. Attach halts this core." :
        "Standalone MAIN0 core 0 only. Never load over a running multicore xESK.") : "";
    $("effect").textContent = {
        attach:"Attach halts the selected target. No program load requested.",
        demo:"Resets the "+(msp?"MSPM0G3507":"TM4C")+" and replaces demo RAM. Leaves flash intact.",
        flash:"Choose Attach or Flash and debug. Flash writes the target.",
        iram:"Reset manually before F5. Check IRAM addresses against your linker map.",
        srst:"Issues a physical reset before loading IRAM. Unverified on the perfboard.",
        ram:"Resets and loads directly linked TCM or SRAM via GDB.",
        axi:"Loads directly linked SRAM via AXI-AP without reset."
    }[mode];
    $("summary").textContent = [$("cpu").selectedOptions[0].text, $("mode").selectedOptions[0].text,
        (tcp ? "TCP port "+(4440+Number(val("lane"))) : "USB interface "+(4+Number(val("lane"))))+" / DAP"+val("lane"),
        val("protocol").toUpperCase()+" / "+val("rate")+" kHz"].join("\n");
}
function pathOf(input, absolute=false) {
    const path = input.replace(/\\/g,"/");
    const full = /^(?:[a-z]:\/|\/(?!\/))/i.test(path);
    requireValue(path && (!absolute || full) && !/[\x00-\x1f$"{};<>|*?\[\]`]/.test(path) &&
        !path.split("/").includes("..") && !path.startsWith("//") && !path.replace(/^[a-z]:\//i,"").includes(":"),
        "Use a simple "+(absolute?"absolute ":"")+"path without variables or parent traversal.");
    return full ? path : root+"/"+path;
}
function filePath(id, extension) {
    const path = pathOf(val(id+"Path")), f = $(id).files[0];
    requireValue(extension.test(path) && (!f || path.split("/").pop() === f.name),
        "Check the "+id.toUpperCase()+" path and selected filename.");
    return path;
}
function inspect(bytes,cpu,mode) {
    const d = new DataView(bytes);
    requireValue(d.byteLength>=52 && d.getUint32(0)===0x7f454c46 && d.getUint8(4)===1,"Select a 32-bit ELF.");
    const little = d.getUint8(5)===1;
    const u16 = n => d.getUint16(n,little), u32 = n => d.getUint32(n,little);
    requireValue((little || (d.getUint8(5)===2 && ["r4","custom"].includes(cpu))) && u16(18)===40,"Check ELF architecture and byte order.");
    const entry = u32(24), k3 = cpu==="r5";
    if (["iram","srst","ram","axi"].includes(mode)) {
        const start=u32(28), stride=u16(42), count=u16(44);
        requireValue(u16(16)===2 && start>=52 && stride>=32 && start+stride*count<=d.byteLength && (!k3 || entry%4===0),"Invalid linked ELF or program header table.");
        let matches=0;
        for (let i=0;i<count;i++) {
            const p=start+i*stride;
            if (u32(p)!==1) continue;
            const offset=u32(p+4), a=u32(p+8), load=u32(p+12), n=u32(p+16), m=u32(p+20), end=a+m;
            if (!m && !n) continue;
            requireValue(n<=m && (!n || offset+n<=d.byteLength) && end<=2**32 && load+n<=2**32,"Invalid RAM segment.");
            const local = end<=0x8000 || (a>=0x41010000 && end<=0x41018000);
            if (k3) requireValue(((!n || a===load) && ((mode!=="axi" && local) || (a>=0x70000000 && end<=0x70200000))),"Check R5F load addresses. AXI requires directly linked on-chip SRAM.");
            if ((u32(p+24)&1) && entry>=a && entry<a+n) matches++;
        }
        requireValue(matches===1,"Expected one executable RAM segment containing the entry point.");
    }
    return {entry:"0x"+entry.toString(16).padStart(8,"0"),endian:little?"little":"big"};
}
function ramCommands(mode,soc,image,elf) {
    const cmds=["set confirm off","set pagination off","set remotetimeout 120","set breakpoint pending on"];
    if (mode==="srst") cmds.push("monitor reset run","monitor sleep 500");
    cmds.push("monitor halt","monitor wait_halt 5000");
    if (mode==="iram" || mode==="srst") return [...cmds,"load"];
    const primary=soc+".cpu.main0_r5.0";
    const halted='monitor if {['+primary+' curstate] ne "halted"} {error {R5 core is not halted}}';
    cmds.push(halted,"monitor rbp all","monitor rwp all");
    if (mode==="axi") {
        requireValue(!elf.startsWith(root),"AXI-AP needs the absolute ELF path.");
        cmds.push("monitor targets "+soc+".axi_ap","monitor load_image {"+elf+"}","monitor targets "+primary);
    } else cmds.push("monitor reset halt","monitor sleep 500","monitor "+primary+" arp_examine","monitor halt","monitor wait_halt 5000");
    cmds.push(halted,"set $cpsr = 0x1df");
    if (mode==="ram") cmds.push("load");
    cmds.push("monitor arm mcr 15 0 7 5 0 0");
    if (mode==="axi") cmds.push("maintenance flush register-cache");
    return [...cmds,"set $pc = "+image.entry];
}
function build(image) {
    const cpu=val("cpu"), mode=val("mode"), lane=val("lane"), protocol=val("protocol"), rate=val("rate");
    const demo=mode==="demo", custom=cpu==="custom", k3=cpu==="r5", r4=cpu==="r4", tcp=val("link")==="TCP";
    const ram=["iram","srst","ram","axi"].includes(mode), soc=val("device")==="AM243x"?"am243":"am642";
    const msp=cpu==="m0plus";
    if (msp) requireValue(protocol==="swd","MSPM0G3507 requires SWD.");
    const elf=demo ? support+(msp?"demo/mspm0g3507.out":"demo/tm4c1294xl.out") : filePath("elf",/\.(elf|out|axf)$/i);
    const cmds=["set xESK_LANE "+lane,"set xESK_TRANSPORT "+protocol,"set xESK_KHZ "+rate];
    if (tcp) {
        const h=val("host").toLowerCase();
        const ip=h.split(".");
        requireValue(/^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.local$/.test(h) ||
            (ip.length===4 && ip.every(n=>/^(0|[1-9]\d{0,2})$/.test(n) && +n<=255)),"Enter an IPv4 address or a .local name without the port.");
        cmds.push("set xESK_HOST "+h);
    } else if (val("serial")) {
        const serial=val("serial");
        requireValue(/^[a-z0-9_-]{1,100}$/i.test(serial),"Check the USB serial.");
        cmds.push("set xESK_SERIAL "+(/^xesk[0-9a-f]{12}$/i.test(serial)?"xESK"+serial.slice(4).toLowerCase():serial));
    }
    if (k3) {
        requireValue(protocol==="jtag" && (!ram || $("core").selectedIndex===0),"Select JTAG and a supported R5F core.");
        cmds.push("set SOC "+soc,"set xESK_CORE "+val("core"));
    }
    if (r4) {
        requireValue(/^\d{1,3}$/.test(val("ap")) && +val("ap")<256,"Debug AP must be 0 to 255.");
        requireValue(/^0x[\da-f]{1,8}$/i.test(val("base")) && Number(val("base"))%4096===0,"Enter a 4 KiB aligned hexadecimal debug base.");
        cmds.push("set xESK_CPU R4F","set xESK_AP "+Number(val("ap")),"set xESK_BASE "+val("base"),"set xESK_ENDIAN "+image.endian);
    }
    if (ram) requireValue(/^[A-Za-z_]\w{0,127}$/.test(val("stop")),"Enter a simple breakpoint symbol.");
    if (mode==="srst") requireValue($("srst").checked,"Verify SRST support or choose manual reset.");
    const files=[support+(msp?"mspm0g3507.cfg":r4?"cortex-r.cfg":k3?"k3-r5.cfg":"tm4c1294.cfg")], dirs=[];
    if (custom) {
        const cfg=filePath("cfg",/\.cfg$/i);
        files.splice(0,1,support+"adapter.cfg",cfg,support+"clock.cfg");
        dirs.push(cfg.slice(0,cfg.lastIndexOf("/")));
    }
    if (val("scripts")) dirs.push(pathOf(val("scripts"),true));
    const tag=["xESK",msp?"MSPM0G3507":cpu.toUpperCase(),...(k3?[val("device"),val("core")]:[]),val("link"),"DAP"+lane,protocol,mode].join("-");
    const configs=[];
    for (const attach of demo?[false]:mode==="attach"?[true]:[true,false]) {
        const label=attach?"Attach":demo?"RAM blink + counter":ram?"Load to "+val("stop"):"Flash and debug";
        const c={name:tag+" / "+label,type:"cortex-debug",request:attach?"attach":"launch",
            cwd:demo?support+"demo":root,executable:elf,servertype:"openocd",configFiles:files,
            openOCDPreConfigLaunchCommands:[...cmds]};
        if (dirs.length) c.searchDir=dirs;
        if (val("bin")) {
            c.armToolchainPath=pathOf(val("bin"),true).replace(/\/$/,"");
            c.gdbPath=c.armToolchainPath+"/arm-none-eabi-gdb"+(/^[a-z]:/i.test(c.armToolchainPath)?".exe":"");
        }
        if (val("ocd")) {
            c.serverpath=pathOf(val("ocd"),true);
            requireValue(/\/openocd(\.exe)?$/i.test(c.serverpath),"Enter the full path to openocd or openocd.exe.");
        }
        if (attach && (custom || k3 || r4 || msp)) {
            c.overrideAttachCommands=["monitor halt"];
            c.overrideResetCommands=["monitor halt"];
        } else if (demo) {
            c.overrideResetCommands=c.overrideLaunchCommands=["monitor reset halt","load","set $sp = "+(msp?"0x20208000":"0x20008000"),"set $pc = main"];
            c.breakAfterReset=true;
        } else if (!attach && ram) {
            if (mode==="srst") c.openOCDPreConfigLaunchCommands.push("set xESK_SRST 1");
            c.overrideLaunchCommands=ramCommands(mode,soc,image,elf);
            c.overrideResetCommands=["monitor halt"];
            c.runToEntryPoint=val("stop");
        } else if (!attach) c.runToEntryPoint="main";
        configs.push(c);
    }
    const workspace={folders:[{path:"."}],extensions:{recommendations:["marus25.cortex-debug"]},
        launch:{version:"0.2.0",configurations:configs}};
    return {tag,text:JSON.stringify(workspace,null,2)+"\n"};
}
// Store-only ZIP for a small, fixed set of local support files.
function archive(result) {
    const enc=new TextEncoder(), parts=[], directory=[];
    let pos=0, size=0;
    const little=(v,n=4)=>Array.from({length:n},(_,i)=>(v>>>(8*i))&255);
    const word=v=>little(v,2);
    const entries=[[result.tag+".code-workspace",enc.encode(result.text)]];
    for (const [name,data] of Object.entries(assets))
        entries.push(["xesk-support/"+name,Uint8Array.from(atob(data),c=>c.charCodeAt(0))]);
    for (const [name,data] of entries) {
        const file=enc.encode(name);
        let crc=-1;
        for (const byte of data) {
            crc^=byte;
            for (let b=0;b<8;b++) crc=(crc>>>1)^((crc&1)?0xedb88320:0);
        }
        const fields=[20,0,0,0,0,0,0,0,33,0,...little(~crc),...little(data.length),...little(data.length),...word(file.length),0,0];
        const header=new Uint8Array([80,75,3,4,...fields,...file]);
        const index=new Uint8Array([80,75,1,2,20,0,...fields,...Array(10).fill(0),...little(pos),...file]);
        parts.push(header,data);
        directory.push(index);
        pos+=header.length+data.length;
        size+=index.length;
    }
    const n=entries.length;
    return new Blob([...parts,...directory,new Uint8Array([80,75,5,6,0,0,0,0,...word(n),...word(n),...little(size),...little(pos),0,0])],{type:"application/zip"});
}
let checkedFile, checkedBytes;
async function refresh(id="") {
    const seq=++revision;
    current=null;
    $("preview").textContent=$("error").textContent="";
    $("single").disabled=$("bundle").disabled=true;
    try {
        updateControls(id);
        let image;
        if (val("mode")!=="demo") {
            const file=$("elf").files[0];
            requireValue(file && file.size<=128*1024*1024,"Choose your target ELF (up to 128 MiB) for local validation.");
            if (file !== checkedFile) {
                checkedFile=file;
                checkedBytes=file.arrayBuffer();
            }
            const bytes=await checkedBytes;
            if (seq!==revision) return;
            image=inspect(bytes,val("cpu"),val("mode"));
        }
        current=build(image);
        $("preview").textContent=current.text;
        $("single").disabled=$("bundle").disabled=false;
    } catch(e) {
        if (seq===revision) $("error").textContent=e.message;
    }
}
$("settings").oninput=e=>refresh(e.target.id);
for (const id of ["bundle","single"]) $(id).onclick=()=>{
    if (!current) return;
    const zip=id==="bundle", a=document.createElement("a");
    a.download=current.tag+(zip?".zip":".code-workspace");
    a.href=URL.createObjectURL(zip?archive(current):new Blob([current.text],{type:"application/json"}));
    a.click();
    setTimeout(()=>URL.revokeObjectURL(a.href),30000);
};
refresh();
