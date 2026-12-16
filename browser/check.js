// SPDX-License-Identifier: Apache-2.0
(async () => {
    try {
        const check = (ok,message) => { if (!ok) throw Error(message); };
        const choose = async (id,v) => { $(id).value=v; await refresh(id); };
        const configs = () => JSON.parse(current.text).launch.configurations;
        const file = (id,name,bytes) => {
            const transfer=new DataTransfer();
            transfer.items.add(new File([bytes],name));
            $(id).files=transfer.files;
        };
        const demo=current, examples=[configs()[0]];
        check(configs()[0].executable===support+"demo/tm4c1294xl.out","TM4C RAM");
        check(configs()[0].breakAfterReset && !configs()[0].serverpath,"default demo");
        await choose("cpu","m0plus");
        const msp=current, mspDemo=configs()[0];
        check(val("lane")==="2" && val("protocol")==="swd" && $("protocol").disabled &&
            mspDemo.openOCDPreConfigLaunchCommands.includes("set xESK_KHZ 1000"),"MSPM0 defaults");
        check(mspDemo.configFiles[0]===support+"mspm0g3507.cfg" &&
            mspDemo.executable===support+"demo/mspm0g3507.out" && mspDemo.breakAfterReset,"MSPM0 RAM");
        await choose("protocol","jtag");
        check(!current,"MSPM0 accepted JTAG");
        await choose("protocol","swd");
        await choose("lane","1");
        await choose("link","TCP");
        await choose("host","probe.local");
        check(configs()[0].openOCDPreConfigLaunchCommands.includes("set xESK_LANE 1") &&
            configs()[0].openOCDPreConfigLaunchCommands.includes("set xESK_HOST probe.local"),"MSPM0 TCP");
        await choose("link","USB");
        await choose("cpu","m4");
        check(!$("protocol").disabled && val("lane")==="1","restore TM4C");
        await choose("protocol","jtag");
        check(!Array.from($("rate").options).some(x=>x.value==="10000"),"TM4C ceiling");
        await choose("lane","2");
        await choose("ocd","C:/Tools/openocd/bin/openocd.exe");
        await choose("scripts","C:/Tools/openocd/share/openocd/scripts");
        await choose("serial","XESK012345ABCDEF");
        const usb = configs()[0];
        check(usb.serverpath==="C:/Tools/openocd/bin/openocd.exe" &&
            usb.searchDir.includes("C:/Tools/openocd/share/openocd/scripts"),"WinUSB paths");
        check(usb.openOCDPreConfigLaunchCommands.includes("set xESK_LANE 2") &&
            usb.openOCDPreConfigLaunchCommands.includes("set xESK_SERIAL xESK012345abcdef"),"DAP2 identity");
        await choose("link","TCP");
        await choose("host","bad;exit");
        check(!current,"unsafe host");
        await choose("host","lab-bench.local");
        check(configs()[0].openOCDPreConfigLaunchCommands.includes("set xESK_HOST lab-bench.local") &&
            !configs()[0].openOCDPreConfigLaunchCommands.some(s=>s.includes("xESK_SERIAL")),"TCP routing");
        examples.push(configs()[0]);
        await choose("cpu","r4");
        check(val("base")==="0x80005000" && val("ap")==="0" && !$("base").readOnly,"R4 defaults");
        const bytes=new Uint8Array(88), dv=new DataView(bytes.buffer);
        bytes.set([127,69,76,70,1,1,1]);
        for (const [p,v] of [[16,2],[18,40],[42,32],[44,1]]) dv.setUint16(p,v,true);
        for (const [p,v] of [[24,0x70080000],[28,52],[52,1],[56,84],[60,0x70080000],[64,0x70080000],[68,4],[72,4],[76,5]])
            dv.setUint32(p,v,true);
        file("elf","test.out",bytes);
        await refresh("elf");
        await choose("base","0x123");
        check(!current,"alignment");
        await choose("base","0x80123000");
        await choose("ap","3");
        await choose("mode","iram");
        check(configs()[1].openOCDPreConfigLaunchCommands.includes("set xESK_AP 3"),"AP override");
        check(configs()[1].runToEntryPoint==="C_Entry","IRAM entry");
        examples.push(configs()[1]);
        await choose("mode","srst");
        check(!current,"SRST guard");
        $("srst").checked=true;
        await refresh("srst");
        check(!configs()[0].openOCDPreConfigLaunchCommands.includes("set xESK_SRST 1"),"attach isolation");
        check(configs()[1].overrideLaunchCommands.includes("monitor reset run"),"reset");
        await choose("cpu","r5");
        let count=0;
        for (const link of ["USB","TCP"]) for (const lane of ["1","2"])
            for (const device of ["AM243x","AM644x"]) for (let i=0;i<4;i++) {
                $("link").value=link;
                $("lane").value=lane;
                $("device").value=device;
                $("core").selectedIndex=i;
                await refresh("core");
                check(val("base")===bases[i] && val("ap")==="1" && $("base").readOnly,"K3 mapping");
                const cfg=configs()[0];
                check(cfg.openOCDPreConfigLaunchCommands.includes("set xESK_CORE "+val("core")),"core");
                check(cfg.openOCDPreConfigLaunchCommands.includes("set SOC "+(device==="AM243x"?"am243":"am642")),"SOC");
                check(cfg.request==="attach" && !cfg.overrideLaunchCommands,"attach");
                examples.push(cfg);
                count++;
            }
        await choose("mode","ram");
        check($("core").disabled && configs()[1].overrideLaunchCommands.includes("load"),"CPU RAM");
        await choose("mode","axi");
        check(!current,"AXI absolute path");
        await choose("elfPath","C:/my project/test.out");
        check(configs()[1].overrideLaunchCommands.includes("monitor load_image {C:/my project/test.out}"),"AXI");
        dv.setUint32(60,0x80000000,true);
        try { inspect(bytes.buffer,"r5","ram"); throw Error("DDR accepted"); }
        catch (e) { check(e.message.includes("load addresses"),"DDR check"); }
        await choose("cpu","r4");
        check(val("base")==="0x80123000" && val("ap")==="3","retained edits");
        await choose("cpu","custom");
        file("cfg","target.cfg","test");
        await refresh("cfg");
        await choose("mode","flash");
        await choose("bin","C:/Arm/bin");
        await choose("ocd","C:/Tools/openocd.exe");
        check(configs()[0].configFiles[1]===root+"/target.cfg" && configs()[1].runToEntryPoint==="main","custom");
        check(configs()[0].gdbPath==="C:/Arm/bin/arm-none-eabi-gdb.exe","manual tools");
        await choose("cpu","m4");
        await choose("mode","flash");
        check(configs()[1].request==="launch","TM4C flash");
        await choose("cpu","m0plus");
        await choose("mode","attach");
        check(configs().length===1 && configs()[0].request==="attach" &&
            configs()[0].overrideAttachCommands.join()==="monitor halt","MSPM0 attach");
        await choose("mode","flash");
        check(configs()[1].request==="launch" && configs()[1].runToEntryPoint==="main","MSPM0 flash");
        const payload = new Uint8Array(await archive(demo).arrayBuffer());
        const mspZip = new Uint8Array(await archive(msp).arrayBuffer());
        document.body.textContent=JSON.stringify({count,examples,msp:btoa(Array.from(mspZip,n=>String.fromCharCode(n)).join("")),data:btoa(Array.from(payload,n=>String.fromCharCode(n)).join(""))});
    } catch(e) { document.body.textContent=String(e)+" "+e.stack; }
})();