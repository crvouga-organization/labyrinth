# Translate the game's own HLSL to GLSL ES 3 for the offline renderer.
from pathlib import Path
import re,subprocess
root=Path('Assets/Labyrinth/Rendering/Resources').resolve()
temp=Path('.local/studio/light').resolve()
temp.mkdir(parents=True,exist_ok=True)
bin=Path('.local/studio/tools/usr/bin').resolve()
disk=Path(__file__).with_name('proxy.hlsl').read_text()
def validate(code,stage,entry,variant):
    base=entry+variant
    name=temp/(base+'.hlsl')
    code=code.replace('#include "LabyrinthLight.hlsl"',(root/'LabyrinthLight.hlsl').read_text())
    code=code.replace('#include "LabyrinthWater.hlsl"',(root/'LabyrinthWater.hlsl').read_text())
    code=re.sub(r' *(#include |#pragma ).*','',code)
    name.write_text(disk+code)
    binary=temp/(base+'.spv')
    shader=temp/(base+'.'+stage)
    subprocess.run([bin/'glslangValidator','-D','-S',stage,'-e',entry,'--auto-map-locations','--auto-map-bindings','-V',name,'-o',binary],check=True)
    subprocess.run([bin/'spirv-val',binary],check=True)
    subprocess.run([bin/'spirv-cross',binary,'--es','--version','300','--output',shader],check=True)
    subprocess.run([bin/'glslangValidator',shader],check=True)
district=(root/'LabyrinthDistrict.shader').read_text()
shared=district.split('HLSLINCLUDE')[1].split('ENDHLSL')[0]
for variant, pre in [('', ''), ('Cards','#define _FOLIAGE 1\n')]:
    for part in district.split('HLSLPROGRAM')[1:]:
        part=part.split('ENDHLSL')[0]
        code=pre+shared+part
        for stage,name in [('vert','vertex'),('frag','fragment')]:
            entry=re.search('#pragma '+name+' (\\w+)',part).group(1)
            validate(code,stage,entry,variant)
            if entry=='DistrictFragment':
                validate('#define _ADDITIONAL_LIGHTS 1\n'+code,stage,entry,variant+'Lamps')
sky=(root/'LabyrinthSky.shader').read_text().split('HLSLPROGRAM')[1].split('ENDHLSL')[0]
validate(sky,'vert','SkyVertex','')
validate(sky,'frag','SkyFragment','')
people=(root/'LabyrinthPeople.shader').read_text()
shared=people.split('HLSLINCLUDE')[1].split('ENDHLSL')[0]
for part in people.split('HLSLPROGRAM')[1:3]:
    part=part.split('ENDHLSL')[0]
    for stage,name in [('vert','vertex'),('frag','fragment')]:
        validate('#define _ADDITIONAL_LIGHTS 1\n'+shared+part,stage,re.search('#pragma '+name+' (\\w+)',part).group(1),'')
