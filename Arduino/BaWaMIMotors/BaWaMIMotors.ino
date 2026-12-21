// BaWaMI WPF BWM1 companion for an Arduino Uno R3.
// Connect pins to driver logic inputs only. Motors require external drivers.
#include <Arduino.h>
const byte pwmPins[2]={5,6}, stepPins[2]={8,9};
unsigned long halfPeriod[2]={}, lastEdge[2]={}, lastPacket=0;
bool level[2]={}, streaming=false;
char line[40];
byte used=0;
bool overflowed=false;

void outputs(unsigned int d0,unsigned int d1,unsigned int s0,unsigned int s1){
  unsigned int dc[]={d0,d1}, stepHz[]={s0,s1};
  for(byte i=0;i<2;i++){
    analogWrite(pwmPins[i],(dc[i]*255UL+255)/511);
    halfPeriod[i]=stepHz[i]?500000UL/stepHz[i]:0;
    if(!halfPeriod[i]){
      digitalWrite(stepPins[i],LOW);
      level[i]=false;
    }
  }
}
void setup(){
  for(byte i=0;i<2;i++){
    pinMode(pwmPins[i],OUTPUT);
    pinMode(stepPins[i],OUTPUT);
  }
  outputs(0,0,0,0);
  Serial.begin(115200);
}
void receiveLine(){
  if(strcmp(line,"BWM?")==0){
    outputs(0,0,0,0);
    streaming=false;
    Serial.println(F("BWM1"));
    return;
  }
  if(line[0]!='M'||line[1]!=' ')return;
  const char* p=line+2;
  unsigned int values[4]={};
  for(byte i=0;i<4;i++){
    if(*p<'0'||*p>'9')return;
    while(*p>='0'&&*p<='9'){
      values[i]=values[i]*10+(*p++-'0');
      if(values[i]>(i<2?511:4000))return;
    }
    if(i<3&&*p++!=' ')return;
  }
  if(*p)return;
  outputs(values[0],values[1],values[2],values[3]);
  lastPacket=millis();
  streaming=true;
}
void loop(){
  if(streaming&&millis()-lastPacket>=300){
    outputs(0,0,0,0);
    streaming=false;
  }
  unsigned long now=micros();
  for(byte i=0;i<2;i++){
    if(halfPeriod[i]&&now-lastEdge[i]>=halfPeriod[i]){
      lastEdge[i]=now;
      level[i]=!level[i];
      digitalWrite(stepPins[i],level[i]);
    }
  }
  if(Serial.available()){
    char c=Serial.read();
    if(c=='\n'){
      line[used]=0;
      if(!overflowed)receiveLine();
      used=0;
      overflowed=false;
    }else if(c!='\r'){
      if(used<sizeof(line)-1)line[used++]=c;
      else overflowed=true;
    }
  }
}
