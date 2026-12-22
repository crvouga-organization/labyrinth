#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include <assert.h>
#include <unistd.h>
#include <EGL/egl.h>
#include <GLES3/gl3.h>
static int W=1120,H=700;
#define CHECK() do{GLenum err=glGetError();if(err!=GL_NO_ERROR){fprintf(stderr,"GL error %d at %d\n",err,__LINE__);exit(2);}}while(0)
static unsigned char *readBlock(FILE *f,int len){
 unsigned char*data=malloc(len+1); assert(fread(data,1,len,f)==len);data[len]=0;return data;
}
static GLuint shader(GLenum type,const char*name){
 FILE*f=fopen(name,"rb"); assert(f);fseek(f,0,SEEK_END);int len=ftell(f);rewind(f);
 char*data=(char*)readBlock(f,len);fclose(f);
 char*p=data;while((p=strstr(p,"_entryPointOutput_"))!=NULL){ memcpy(p,strstr(name,"Sky")?"input_":"i_",strstr(name,"Sky")?6:2);memmove(p+(strstr(name,"Sky")?6:2),p+18,strlen(p+18)+1);}
 GLuint sh=glCreateShader(type);
 glShaderSource(sh,1,(const char**)&data,NULL);glCompileShader(sh);GLint ok=0;glGetShaderiv(sh,GL_COMPILE_STATUS,&ok);
 if(!ok){char msg[8000];glGetShaderInfoLog(sh,8000,NULL,msg);fprintf(stderr,"%s %s\n",name,msg);exit(3);}
 free(data);return sh;
}
static GLuint program(const char*vs,const char*fs){
 GLuint prog=glCreateProgram();glAttachShader(prog,shader(GL_VERTEX_SHADER,vs));glAttachShader(prog,shader(GL_FRAGMENT_SHADER,fs));
 glLinkProgram(prog);GLint ok=0;glGetProgramiv(prog,GL_LINK_STATUS,&ok);
 if(!ok){char msg[8000];glGetProgramInfoLog(prog,8000,NULL,msg);fprintf(stderr,"%s\n",msg);exit(3);}
 glUseProgram(prog);GLuint i=glGetUniformBlockIndex(prog,"UnityProxy");
 if(i!=GL_INVALID_INDEX)glUniformBlockBinding(prog,i,0);i=glGetUniformBlockIndex(prog,"UnityPerMaterial");
 if(i!=GL_INVALID_INDEX)glUniformBlockBinding(prog,i,1);
 i=glGetUniformBlockIndex(prog,"StudyLamps");
 if(i!=GL_INVALID_INDEX)glUniformBlockBinding(prog,i,2);
 const char* names[]={"Glazes","Pigments","Clouds","Cutouts","GroundCover","DepthMap","Coast","Contacts"};
 for(int i=0;i<8;i++){
 char sampler[256];sprintf(sampler,"SPIRV_Cross_Combined_%ssampler_%s",names[i],names[i]);glUniform1i(glGetUniformLocation(prog,sampler),i);
 }
 glUniform1i(glGetUniformLocation(prog,"SPIRV_Cross_Combined_BonesSPIRV_Cross_DummySampler"),8);
 CHECK();return prog;
}
static void texture(FILE*f, int unit,int w,int h,int layers){
 int size=w*h*layers*4;void*data=readBlock(f,size);GLenum t=layers>1?GL_TEXTURE_2D_ARRAY:GL_TEXTURE_2D;
 GLuint id;glGenTextures(1,&id);glActiveTexture(GL_TEXTURE0+unit);glBindTexture(t,id);
 glTexParameteri(t,GL_TEXTURE_WRAP_S,unit==1||unit==3||unit==6?GL_CLAMP_TO_EDGE:GL_REPEAT);glTexParameteri(t,GL_TEXTURE_WRAP_T,unit==1||unit==3||unit==6?GL_CLAMP_TO_EDGE:GL_REPEAT);
 glTexParameteri(t,GL_TEXTURE_MAG_FILTER,GL_LINEAR);glTexParameteri(t,GL_TEXTURE_MIN_FILTER,unit==1||unit==6?GL_LINEAR:GL_LINEAR_MIPMAP_LINEAR);
 if(layers>1)glTexImage3D(t,0,GL_RGBA8,w,h,layers,0,GL_RGBA,GL_UNSIGNED_BYTE,data);
 else glTexImage2D(t,0,unit==1?GL_SRGB8_ALPHA8:GL_RGBA8,w,h,0,GL_RGBA,GL_UNSIGNED_BYTE,data);
 if(unit!=1&&unit!=6)glGenerateMipmap(t);CHECK();free(data);
}
static GLuint buffer(GLenum kind,int bytes,void*data){
 GLuint id;glGenBuffers(1,&id);glBindBuffer(kind,id);glBufferData(kind,bytes,data,GL_STATIC_DRAW);return id;
}
static void uniforms(GLuint id,int bytes,void*ptr,int slot){
 glBindBuffer(GL_UNIFORM_BUFFER,id);glBufferSubData(GL_UNIFORM_BUFFER,0,bytes,ptr);glBindBufferBase(GL_UNIFORM_BUFFER,slot,id);
}
static void readback(int cam){
 GLubyte *data=malloc(W*H*4);glReadPixels(0,0,W,H,GL_RGBA,GL_UNSIGNED_BYTE,data);
 char filename[512];sprintf(filename,"%s/f%d.rgb",getenv("FRAMES"),cam);FILE*out=fopen(filename,"wb");assert(out);
 for(int y=H-1;y>=0;y--)for(int x=0;x<W;x++)for(int c=0;c<3;c++){
   float a=data[4*(y*W+x)+c]/255.f;
   fputc((int)(255*(a<.0031308f?12.92f*a:1.055f*powf(a,1/2.4f)-.055f)+.5f),out);
 }
 fclose(out);free(data);
}
// People are posed by the game's own vertex shader from a sheet of bones.
// One sheet a camera, so a run of cameras can be a walk.
static struct {int sheets,rows,wide,count;float*bones;GLuint vao,look,cast,sheet;} folk;
static void loadFolk(const char*name){
 FILE*f=fopen(name,"rb");if(!f)return;int head[5];assert(fread(head,4,5,f)==5);
 folk.sheets=head[0];folk.rows=head[1];folk.wide=head[2];folk.count=head[4];
 folk.bones=(float*)readBlock(f,head[0]*head[1]*head[2]*16);
 folk.look=program("PeopleVertex.vert","PeopleFragment.frag");folk.cast=program("PeopleCast.vert","PeopleSolid.frag");
 glGenVertexArrays(1,&folk.vao);glBindVertexArray(folk.vao);
 GLuint id;glGenBuffers(1,&id);glBindBuffer(GL_ARRAY_BUFFER,id);glBufferData(GL_ARRAY_BUFFER,head[3]*40,readBlock(f,head[3]*40),GL_STATIC_DRAW);
 glGenBuffers(1,&id);glBindBuffer(GL_ELEMENT_ARRAY_BUFFER,id);glBufferData(GL_ELEMENT_ARRAY_BUFFER,head[4]*4,readBlock(f,head[4]*4),GL_STATIC_DRAW);
 glVertexAttribPointer(0,3,GL_FLOAT,GL_FALSE,40,0);glVertexAttribPointer(1,4,GL_BYTE,GL_TRUE,40,(void*)12);glVertexAttribPointer(2,4,GL_UNSIGNED_BYTE,GL_TRUE,40,(void*)16);
 glVertexAttribPointer(3,2,GL_FLOAT,GL_FALSE,40,(void*)20);for(int i=0;i<3;i++)glVertexAttribPointer(4+i,4,GL_UNSIGNED_BYTE,GL_TRUE,40,(void*)(long)(28+4*i));
 for(int i=0;i<7;i++)glEnableVertexAttribArray(i);
 glGenTextures(1,&folk.sheet);glActiveTexture(GL_TEXTURE8);glBindTexture(GL_TEXTURE_2D,folk.sheet);
 glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_MIN_FILTER,GL_NEAREST);glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_MAG_FILTER,GL_NEAREST);CHECK();fclose(f);
}
static void showFolk(int cam,int cast){
 if(!folk.count)return;
 glActiveTexture(GL_TEXTURE8);glBindTexture(GL_TEXTURE_2D,folk.sheet);
 glTexImage2D(GL_TEXTURE_2D,0,GL_RGBA32F,folk.wide,folk.rows,0,GL_RGBA,GL_FLOAT,folk.bones+(long)(cam%folk.sheets)*folk.rows*folk.wide*4);
 glDisable(GL_CULL_FACE);glUseProgram(cast?folk.cast:folk.look);glBindVertexArray(folk.vao);glDrawElements(GL_TRIANGLES,folk.count,GL_UNSIGNED_INT,0);CHECK();
}
struct Mesh{int cards,n,count;GLuint vao; float low[3],high[3];};
// Frustum reject whole meshes conservatively. Hold 3 m on each side for wind/cloth.
static int visible(struct Mesh *m, float* M){
 for(int r=0;r<3;r++)for(int j=-1;j<=1;j+=2){
  float v=M[15]+j*M[12+r];
  for(int k=0;k<3;k++){
   float t=M[k*4+3]+j*M[k*4+r];
   v+=t*(t>0 ? m->high[k]+3 : m->low[k]-3);
  }
  if(v<0)return 0;
 }
 return 1;
}
int main(int argc,char**argv){
 if(getenv("SIZE"))sscanf(getenv("SIZE"),"%dx%d",&W,&H);
 EGLDisplay display=eglGetDisplay(EGL_DEFAULT_DISPLAY);assert(eglInitialize(display,0,0));eglBindAPI(EGL_OPENGL_ES_API);
 EGLint attrs[]={EGL_SURFACE_TYPE,EGL_PBUFFER_BIT,EGL_RENDERABLE_TYPE,EGL_OPENGL_ES3_BIT,EGL_RED_SIZE,8,EGL_GREEN_SIZE,8,EGL_BLUE_SIZE,8,EGL_DEPTH_SIZE,24,EGL_NONE},count=0;EGLConfig cfg;
 assert(eglChooseConfig(display,attrs,&cfg,1,&count)&&count);
 EGLint surfattrs[]={EGL_WIDTH,W,EGL_HEIGHT,H,EGL_NONE};EGLSurface surface=eglCreatePbufferSurface(display,cfg,surfattrs);
 EGLint ctxattrs[]={EGL_CONTEXT_CLIENT_VERSION,3,EGL_NONE};EGLContext ctx=eglCreateContext(display,cfg,EGL_NO_CONTEXT,ctxattrs);
 assert(eglMakeCurrent(display,surface,surface,ctx));fprintf(stderr,"%s\n",glGetString(GL_RENDERER));
 if(getenv("SHADERS"))assert(chdir(getenv("SHADERS"))==0);
 GLuint sky=program("SkyVertex.vert","SkyFragment.frag");
 GLuint district=program("DistrictVertex.vert","DistrictFragmentLamps.frag");
 GLuint cards=program("DistrictVertexCards.vert","DistrictFragmentCardsLamps.frag");
 GLuint solidDepth=program("DepthVertex.vert","DepthFragment.frag");
 GLuint cardsDepth=program("DepthVertexCards.vert","DepthFragmentCards.frag");
 FILE*f=fopen(argc>1?argv[1]:"samples/scene.bin","rb");assert(f);
 if(getenv("FOLK"))loadFolk(getenv("FOLK"));
 texture(f,0,256,256,18);texture(f,1,32,15,1);texture(f,2,512,512,1);texture(f,3,512,512,1);
 GLubyte *field=readBlock(f,1024*1024);GLuint ground;glGenTextures(1,&ground);glActiveTexture(GL_TEXTURE4);glBindTexture(GL_TEXTURE_2D,ground);
 glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_WRAP_S,GL_CLAMP_TO_EDGE);glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_WRAP_T,GL_CLAMP_TO_EDGE);
 glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_MAG_FILTER,GL_LINEAR);glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_MIN_FILTER,GL_LINEAR);
 glTexImage2D(GL_TEXTURE_2D,0,GL_R8,1024,1024,0,GL_RED,GL_UNSIGNED_BYTE,field);free(field);texture(f,6,512,512,1);
 // Static shadows and posed parts. No runtime contact decals.
 GLuint contact;glGenTextures(1,&contact);glActiveTexture(GL_TEXTURE7);glBindTexture(GL_TEXTURE_2D,contact);
 glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_MIN_FILTER,GL_NEAREST);
 GLuint zero=0;glTexImage2D(GL_TEXTURE_2D,0,GL_RGBA8,1,1,0,GL_RGBA,GL_UNSIGNED_BYTE,&zero);
 int nmeshes;assert(fread(&nmeshes,4,1,f)==1);fprintf(stderr,"meshes %d\n",nmeshes);struct Mesh*m=calloc(nmeshes,sizeof(*m));
 for(int i=0;i<nmeshes;i++){
   assert(fread(m+i,4,3,f)==3);int n=m[i].n,c=m[i].count;
   glGenVertexArrays(1,&m[i].vao);glBindVertexArray(m[i].vao);
   void*vertices=readBlock(f,n*32);void*indices=readBlock(f,c*4);
   for(int d=0;d<3;d++){
    m[i].low[d]=1e18;m[i].high[d]=-1e18;
    for(int k=0;k<n;k++){float a=((float*)vertices)[k*8+d];m[i].low[d]=fminf(m[i].low[d],a);m[i].high[d]=fmaxf(m[i].high[d],a);}
   }
   buffer(GL_ARRAY_BUFFER,n*32,vertices);buffer(GL_ELEMENT_ARRAY_BUFFER,c*4,indices);
   glVertexAttribPointer(0,3,GL_FLOAT,GL_FALSE,32,0);glVertexAttribPointer(1,3,GL_FLOAT,GL_FALSE,32,(void*)12);
   glVertexAttribPointer(2,4,GL_UNSIGNED_BYTE,GL_TRUE,32,(void*)24);glVertexAttribPointer(3,4,GL_UNSIGNED_BYTE,GL_TRUE,32,(void*)28);
   for(int j=0;j<4;j++)glEnableVertexAttribArray(j);
   CHECK();free(vertices);free(indices);
 }
 GLuint box;glGenVertexArrays(1,&box);glBindVertexArray(box);
 float cube[24];for(int i=0;i<8;i++)for(int j=0;j<3;j++)cube[i*3+j]=(i&(1<<j))?1:-1;
 unsigned char cubeids[]={0,1,3,0,3,2,4,5,7,4,7,6,0,1,5,0,5,4,2,3,7,2,7,6,0,2,6,0,6,4,1,3,7,1,7,5};
 buffer(GL_ARRAY_BUFFER,sizeof(cube),cube);buffer(GL_ELEMENT_ARRAY_BUFFER,sizeof(cubeids),cubeids);
 glVertexAttribPointer(0,3,GL_FLOAT,GL_FALSE,12,0);glEnableVertexAttribArray(0);
 GLuint proxy=buffer(GL_UNIFORM_BUFFER,192,NULL),material=buffer(GL_UNIFORM_BUFFER,176,calloc(1,176));
 GLuint sb,st;glGenFramebuffers(1,&sb);glGenTextures(1,&st);glActiveTexture(GL_TEXTURE5);glBindTexture(GL_TEXTURE_2D,st);
 glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_WRAP_S,GL_CLAMP_TO_EDGE);glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_WRAP_T,GL_CLAMP_TO_EDGE);
 glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_MAG_FILTER,GL_LINEAR);glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_MIN_FILTER,GL_LINEAR);
 glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_COMPARE_MODE,GL_COMPARE_REF_TO_TEXTURE);glTexParameteri(GL_TEXTURE_2D,GL_TEXTURE_COMPARE_FUNC,GL_LEQUAL);
 glTexImage2D(GL_TEXTURE_2D,0,GL_DEPTH_COMPONENT24,2048,2048,0,GL_DEPTH_COMPONENT,GL_UNSIGNED_INT,NULL);
 glBindFramebuffer(GL_FRAMEBUFFER,sb);glFramebufferTexture2D(GL_FRAMEBUFFER,GL_DEPTH_ATTACHMENT,GL_TEXTURE_2D,st,0);
 GLenum none=GL_NONE;glDrawBuffers(1,&none);glReadBuffer(GL_NONE);
 assert(glCheckFramebufferStatus(GL_FRAMEBUFFER)==GL_FRAMEBUFFER_COMPLETE);CHECK();glBindFramebuffer(GL_FRAMEBUFFER,0);
 glViewport(0,0,W,H);glClearColor(.1,.2,.3,1);glFrontFace(GL_CW);
 GLuint lamps=buffer(GL_UNIFORM_BUFFER,128,NULL);float obs[116]; int cam=0;
 while(fread(obs,sizeof(obs),1,f)==1){
   {int found=argc<=2; for(int k=2;k<argc;k++)if(cam==atoi(argv[k]))found=1; if(!found){cam++;continue;}}
   glBindFramebuffer(GL_FRAMEBUFFER,sb);glViewport(0,0,2048,2048);glClear(GL_DEPTH_BUFFER_BIT);
   float sm[48];memcpy(sm,obs,192);memcpy(sm,obs+32,64);uniforms(proxy,192,sm,0);uniforms(material,144,obs+48,1);
   glEnable(GL_DEPTH_TEST);glEnable(GL_POLYGON_OFFSET_FILL);glPolygonOffset(1.6f,2.0f);
   for(int k=0;k<2;k++){
     if(k)glDisable(GL_CULL_FACE);else glEnable(GL_CULL_FACE);
     glUseProgram(k?cardsDepth:solidDepth);
     for(int i=0;i<nmeshes;i++)if((m[i].cards<4||(m[i].cards>>2)==cam+1)&&(m[i].cards&3)==k&&visible(m+i,sm)){glBindVertexArray(m[i].vao);glDrawElements(GL_TRIANGLES,m[i].count,GL_UNSIGNED_INT,0);}
   }
   showFolk(cam,1);
   glDisable(GL_POLYGON_OFFSET_FILL);glBindFramebuffer(GL_FRAMEBUFFER,0);glViewport(0,0,W,H);CHECK();
   glClear(GL_COLOR_BUFFER_BIT|GL_DEPTH_BUFFER_BIT);
   float sc[48];memcpy(sc,obs,192);sc[12]=sc[13]=sc[15]=0;sc[14]=-.032f;
   uniforms(proxy,192,sc,0);uniforms(material,144,obs+48,1);
   glUseProgram(sky);glDisable(GL_DEPTH_TEST);glDisable(GL_CULL_FACE);glBindVertexArray(box);glDrawElements(GL_TRIANGLES,36,GL_UNSIGNED_BYTE,0);
   uniforms(proxy,192,obs,0);uniforms(lamps,128,obs+84,2);glEnable(GL_DEPTH_TEST);CHECK();
   for(int k=0;k<2;k++){
     if(k)glDisable(GL_CULL_FACE);else glEnable(GL_CULL_FACE);
     glUseProgram(k?cards:district);
     for(int i=0;i<nmeshes;i++)if((m[i].cards<4||(m[i].cards>>2)==cam+1)&&(m[i].cards&1)==k&&visible(m+i,obs)) {
       glBindVertexArray(m[i].vao);glDrawElements(GL_TRIANGLES,m[i].count,GL_UNSIGNED_INT,0);
     }
   }
   showFolk(cam,0);CHECK();readback(cam);{long tri=0;int calls=0;for(int i=0;i<nmeshes;i++)if((m[i].cards<4||(m[i].cards>>2)==cam+1)&&visible(m+i,obs)){tri+=m[i].count/3;calls++;}fprintf(stderr,"frame %d tris %ld calls %d\n",cam,tri,calls);}cam++;
 }
}
