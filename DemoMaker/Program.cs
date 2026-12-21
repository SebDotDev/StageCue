using System.Diagnostics;
using System.Numerics;
using static System.MathF;
if(args.Length!=2) throw new ArgumentException("Provide path to FFmpeg with libx264, then Media directory");
var dir=Path.GetFullPath(args[1]); Directory.CreateDirectory(dir);
const int w=960,h=540,n=144;
var names=new[]{"Ion Bloom","Tidal Ring","Solar Drift","Afterglow","Sun Circuit","Laser Garden","Velvet Orbit","Polar Tunnel","Ember Halo","Ultraviolet"};
var rgb=new byte[w*h*3];
var stars=new (float x,float y,float r,float v)[800];
Random rand=new(247);
for(int i=0;i<stars.Length;i++) stars[i]=(rand.NextSingle(),rand.NextSingle(),rand.NextSingle(),rand.NextSingle());
for(int k=0;k<names.Length;k++){
Console.WriteLine(names[k]);
using var proc=Process.Start(new ProcessStartInfo(args[0],$"-hide_banner -loglevel error -y -f rawvideo -pixel_format rgb24 -s {w}x{h} -r 24 -i - -c:v libx264 -crf 17 -threads 2 -preset veryfast -pix_fmt yuv420p -g 48 -movflags +faststart \"{Path.Combine(dir,names[k]+".mp4")}\""){UseShellExecute=false,RedirectStandardInput=true})!;
for(int f=0;f<n;f++){
 float t=2*PI*f/n;
 Parallel.For(0,w,new ParallelOptions{MaxDegreeOfParallelism=2},ix=>{
 float x=(ix-w*.5f)/h;
 var c=new Vector3[h];
 void streak(float center,float size,Vector3 color){
 int from=Math.Max(0,(int)((center+.5f-6*size)*h)),to=Math.Min(h,(int)((center+.5f+6*size)*h+1));
 for(int j=from;j<to;j++){float d=((j-h*.5f)/h-center)/size;c[j]+=color/(1+d*d);}
 }
 if(k==0||k==3){
 for(int a=0;a<96;a++){
 float u=a/95f;
 float y=k==0?.16f*Sin(x*5+u*3+t)+.095f*Cos(6*x-t+u)+.08f*Sin(u*5+2*t+2*x):.56f*u-.27f+.08f*Sin(x*4+6*u-t)+.043f*Sin(8*x-u*6+t)+.019f*Sin(14*x-2*t);
 var col=Vector3.Lerp(k==0?new(.35f,0,1):new(.02f,.2f,1),k==0?new(1,.04f,.19f):new(.03f,1,.72f),u);
 streak(y,.0011f,col*(a%8==0?.76f:.14f));streak(y,.028f,col*.013f);
 }}
 for(int j=0;j<h;j++){
 float y=(j-h*.5f)/h, r=Sqrt(x*x+y*y),b=Atan2(y,x);
 Vector3 v=c[j]+new Vector3(.013f,.019f,.062f);
 if(k==1){
 float d=r-.246f-.021f*Sin(b*5+t)-.013f*Cos(b*3-t);
 float val=1/(1+1100*d*d)+.18f/(1+20*d*d);
 float l=.5f+.5f*Sin(280*d+8*Cos(b*2+t)+4*t);
 v+=Vector3.Lerp(new(.08f,.33f,1),new(.02f,1,.73f),.5f+.5f*Cos(2*b+t))*val*(.64f+.8f*l*l)+new Vector3(.68f)/(1+290000*d*d);
 }else if(k==2){
 float d=Abs(y-.115f*Sin(4*x+t)-.05f*Sin(9*x-2*t));
 v+=new Vector3(.72f,.14f,.02f)/(1+70*d*d)*(.45f+.32f*Sin(5*x-t)) + new Vector3(.15f,.03f,.08f)/(1+4*r*r);
 }
 if(k==4){
 float horizon=.06f, ground=y-horizon;
 float sun=Sqrt(x*x+(y+.062f)*(y+.062f));
 float intensity=1/(1+26*sun*sun);
 v+=intensity*new Vector3(.63f,.06f,.09f);
 if(ground<=0&&sun<.245f&&(y<-.12f||Sin(148*y-t*2)>.02f))v+=new Vector3(1,.24f-2*y,.04f);
 if(ground>0){
 float grid=Pow(.5f+.5f*Cos(6*x/(.05f+ground)),10)+Pow(.5f+.5f*Cos(6/(.04f+ground)+2*t),7);
 v=new Vector3(.07f,.018f,.15f)+new Vector3(.86f,.06f,.44f)*grid*Min(1,ground*3);
 }
 v+=new Vector3(1,.47f,.2f)/(1+50000*ground*ground);
 }else if(k==5){
 float a=Atan2(x,.44f-y);
 float blades=Pow(.5f+.5f*Cos(46*a+3*t),25);
 v+=Vector3.Lerp(new(.02f,.66f,.45f),new(.58f,1,.05f),.5f+.5f*Sin(8*a+t))*(.24f+blades)*(.65f+.6f*Cos(3*a-t))*(.4f+.5f/(.4f+Abs(y-.44f)));
 }else if(k==6){
 float a=x*Cos(t)-y*Sin(t),d=x*Sin(t)+y*Cos(t);
 float curve=Sqrt(a*a+6*d*d);
 float lit=Max(0,1-r/.244f);
 if(r<.244f)v+=new Vector3(.54f,.05f,.98f)*Pow(1-lit,.65f)*(.6f+.4f*Cos(b-t));
 if(d>0||r>.244f)v+=new Vector3(.81f,.35f,.98f)*(1/(1+4000*(curve-.39f)*(curve-.39f))+.48f/(1+1700*(curve-.46f)*(curve-.46f)));
 v+=new Vector3(.9f,.74f,1)/(1+51000*(r-.245f)*(r-.245f));
 }else if(k==7){
 float phase=21*Log(.045f+r*(.97f+.085f*Cos(4*b+t)))+3*t;
 v+=new Vector3(.05f,.45f,.98f)*(.3f+Pow(.5f+.5f*Cos(phase),17)*1.2f)*Min(1,2*r)*(.9f+.36f*Sin(4*b+t));
 v+=new Vector3(.68f,.9f,1)*Pow(.5f+.5f*Cos(8*b+2*t),36)*r;
 }else if(k==8){
 float edge=r-.25f-.04f*Sin(6*b+t)-.018f*Cos(41*b-2*t);
 v+=new Vector3(1,.35f,.045f)*(.4f/(1+60*edge*edge)+.86f/(1+4600*edge*edge));
 v+=new Vector3(.9f,.69f,.14f)*Pow(.5f+.5f*Cos(62*b+23*r+t),5)/(1+450*edge*edge);
 }else if(k==9){
 float x1=Abs(x)+.1f*Sin(6*y+t);
 float stripe=.5f+.5f*Cos(43*x1-2*t+7*Abs(y-.19f));
 v+=new Vector3(.5f,.04f,.94f)*(.22f+1.45f*Pow(stripe,9))*(.6f+.47f*Sin(12*x1+t+6*y));
 v+=new Vector3(.06f,.56f,.99f)/(1+480*y*y);
 }
 c[j]=v*(1.09f-.62f*r*r);
 }
 foreach(var s in stars){
 float dx=(float)ix/w-s.x-.023f*Sin(t+7*s.r);
 float z=(k==2?1f:.41f)*(.00065f+.004f*s.r*s.r*s.r);
 if(Abs(dx)>4*z)continue;
 float py=s.y-.5f+.04f*Cos(t+10*s.v);
 if(k==2)py=py*.56f+.115f*Sin(4*x+t);
 streak(py,z,(k==2?new Vector3(1,.53f,.12f):new Vector3(.58f,.68f,1))*(.56f+.44f*Sin(2*t+30*s.v))/(1+dx*dx/(z*z)));
 }
 for(int j=0;j<h;j++){int o=(j*w+ix)*3;var v=Vector3.Clamp(c[j]*255,Vector3.Zero,new(255));rgb[o]=(byte)v.X;rgb[o+1]=(byte)v.Y;rgb[o+2]=(byte)v.Z;}
 });
 proc.StandardInput.BaseStream.Write(rgb);
}
proc.StandardInput.Close();proc.WaitForExit();if(proc.ExitCode!=0)throw new Exception("Encoding failed");
}
const int sr=44100,count=sr*32;
using var writer=new BinaryWriter(File.Create(Path.Combine(dir,"Night Signal.wav")));
writer.Write("RIFF"u8);writer.Write(36+2*count);writer.Write("WAVEfmt "u8);writer.Write(16);writer.Write((short)1);writer.Write((short)1);writer.Write(sr);writer.Write(2*sr);writer.Write((short)2);writer.Write((short)16);writer.Write("data"u8);writer.Write(2*count);
int[] root={0,3,-5,-2},steps={0,7,12,15,19,12,7,10};
for(int i=0;i<count;i++){
 float t=(float)i/sr,a=t%.5f,b=t%.25f,r=55*Pow(2,root[(int)t/2%4]/12f);
 float kick=Sin(2*PI*(49*a-1.8f*Exp(-45*a)))*Exp(-14*a);
 float bass=Sin(2*PI*r*a)*Sin(2*PI*a);
 float note=Sin(2*PI*4*r*Pow(2,steps[(int)(t*4)%8]/12f)*b)*Exp(-13*b)*Min(1,100*b);
 writer.Write((short)(11000*(.78f*kick+.45f*bass+.31f*note+.13f*(rand.NextSingle()-.5f)*Exp(-45*b))*Min(1,(32-t)*.5f)));
}
