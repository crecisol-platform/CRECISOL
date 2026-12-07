import { afterNextRender, ChangeDetectionStrategy, Component, effect, inject, Injector, OnDestroy, signal, untracked, viewChild } from '@angular/core';
import { IdentityApiService } from '../identity/identity-api.service';
import { identityDateLabel, identityReferenceLabel } from '../identity/identity-presentation';
import { privacyRightOptions,privacyCategoryOptions,privacyRightLabel,privacyCategoryLabel,isPrivacyRight,isPrivacyCategory,
  type PrivacyIntent,type PrivacyReceipt,type PrivacyRight } from '../identity/privacy-request-client.model';
import type { DelegationChallenge } from '../identity/delegation-client.model';
import { privacyNoticeLabel,privacyMembershipRoleLabel,type PrivacyNoticeReceipt,type RectificationReceipt,type PhotoMinimizationReceipt,type PhotoRestrictionReceipt,type PrivacyIdentityMembershipAccess } from '../identity/privacy-notice-client.model';
import type { PrivacyProfileAccess } from '../identity/privacy-profile-access-client.model';
import { InstitutionalModalComponent } from '../ui/institutional-modal/institutional-modal.component';
import { InstitutionalStateComponent } from '../ui/institutional-system';

@Component({
  selector:'cs-privacy-requests',standalone:true,changeDetection:ChangeDetectionStrategy.OnPush,
  imports:[InstitutionalModalComponent,InstitutionalStateComponent],
  templateUrl:'./privacy-requests.component.html',styleUrl:'./privacy-requests.component.css',
  host:{'(document:visibilitychange)':'onVisibilityChange()','(window:pagehide)':'clearProfile()'}
})
export class PrivacyRequestsComponent implements OnDestroy {
  private readonly identity=inject(IdentityApiService);
  private readonly injector=inject(Injector);
  private readonly review=viewChild<InstitutionalModalComponent>('review');
  readonly available=signal(false);
  readonly opened=signal(false);
  readonly status=signal<'idle'|'loading'|'ready'|'error'>('idle');
  readonly items=signal<readonly PrivacyReceipt[]>([]);
  readonly cursor=signal<string|null>(null);
  readonly chosen=signal<PrivacyRight|null>(null);
  readonly challenge=signal<DelegationChallenge|null>(null);
  readonly busy=signal(false);
  readonly step=signal(1);
  readonly error=signal('');
  readonly receipt=signal<PrivacyReceipt|null>(null);
  readonly noticeRequestId=signal<string|null>(null);
  readonly notice=signal<PrivacyNoticeReceipt|null>(null);
  readonly noticeStatus=signal<'idle'|'loading'|'ready'|'unavailable'>('idle');
  readonly noticeLabel=privacyNoticeLabel;
  readonly membershipRoleLabel=privacyMembershipRoleLabel;
  private noticeEpoch=0;
  readonly profileRequestId=signal<string|null>(null);
  readonly profileAccess=signal<PrivacyProfileAccess|null>(null);
  readonly profileStatus=signal<'idle'|'loading'|'ready'|'unavailable'>('idle');
  private profileEpoch=0;
  readonly membershipRequestId=signal<string|null>(null);
  readonly membershipAccess=signal<PrivacyIdentityMembershipAccess|null>(null);
  readonly membershipStatus=signal<'idle'|'loading'|'ready'|'unavailable'>('idle');
  private membershipEpoch=0;
  readonly rectificationRequestId=signal<string|null>(null);
  readonly rectificationReceipt=signal<RectificationReceipt|null>(null);
  readonly rectificationStatus=signal<'idle'|'loading'|'ready'|'unavailable'>('idle');
  private rectificationEpoch=0;
  readonly photoMinimizationRequestId=signal<string|null>(null);
  readonly photoMinimizationReceipt=signal<PhotoMinimizationReceipt|null>(null);
  readonly photoMinimizationStatus=signal<'idle'|'loading'|'ready'|'unavailable'>('idle');
  private photoMinimizationEpoch=0;
  readonly photoRestrictionRequestId=signal<string|null>(null);
  readonly photoRestrictionReceipt=signal<PhotoRestrictionReceipt|null>(null);
  readonly photoRestrictionStatus=signal<'idle'|'loading'|'ready'|'unavailable'>('idle');
  private photoRestrictionEpoch=0;
  readonly rights=privacyRightOptions;readonly categories=privacyCategoryOptions;
  readonly rightLabel=privacyRightLabel;readonly categoryLabel=privacyCategoryLabel;readonly reference=identityReferenceLabel;
  readonly steps=['Detalle de solicitud','Verificar identidad'];
  private intent:PrivacyIntent|null=null;
  private generation=0;
  private expiryTimer:ReturnType<typeof setTimeout>|undefined;
  constructor(){
    effect(()=>{
      const state=this.identity.state();this.identity.delegationContext();
      untracked(()=>{
        this.reset();
        if(state==='authenticated')void this.probe();
      });
    });
  }
  ngOnDestroy():void{this.reset();}
  private current(g:number):boolean{return g===this.generation&&this.identity.state()==='authenticated';}
  private reset():void{
    ++this.generation;this.available.set(false);this.opened.set(false);this.status.set('idle');
    this.items.set([]);this.cursor.set(null);this.receipt.set(null);this.busy.set(false);this.clearNotice();this.dismiss();
  }
  private async probe():Promise<void>{
    const g=this.generation;
    try{await this.identity.privacyRequests('start');if(this.current(g))this.available.set(true);}
    catch{/* Feature absent or no verified identity: no private surface. */}
  }
  async toggle():Promise<void>{
    if(this.busy()||!this.available())return;
    if(this.opened()){
      ++this.generation;this.opened.set(false);this.items.set([]);this.cursor.set(null);this.receipt.set(null);
      this.status.set('idle');this.clearNotice();this.dismiss();return;
    }
    this.opened.set(true);await this.load();
  }
  async load(cursor='start'):Promise<void>{
    if(!this.opened()||this.busy())return;
    const g=++this.generation;
    this.clearNotice();this.items.set([]);this.cursor.set(null);this.status.set('loading');
    try{
      const page=await this.identity.privacyRequests(cursor);
      if(!this.current(g))return;
      this.items.set(page.items);this.cursor.set(page.nextCursor);this.status.set('ready');
    }catch{if(this.current(g)){this.receipt.set(null);this.status.set('error');}}
  }
  private clearNotice():void{
    ++this.noticeEpoch;this.noticeRequestId.set(null);this.notice.set(null);this.noticeStatus.set('idle');
    this.clearProfile();
  }
  clearProfile():void{
    ++this.profileEpoch;this.profileRequestId.set(null);this.profileAccess.set(null);this.profileStatus.set('idle');
    this.clearRectification();this.clearPhotoMinimization();this.clearPhotoRestriction();this.clearMembership();
  }
  private clearMembership():void{
    ++this.membershipEpoch;this.membershipRequestId.set(null);this.membershipAccess.set(null);this.membershipStatus.set('idle');
  }
  async toggleMembership(requestId:string):Promise<void>{
    if(!this.opened()||this.status()!=='ready'||this.busy()||
       !this.items().some(item=>item.requestId===requestId&&item.right==='access'&&item.category==='identity'))return;
    if(this.membershipRequestId()===requestId){this.clearMembership();return;}
    this.clearNotice();
    const epoch=this.membershipEpoch,g=this.generation,context=this.identity.delegationContext();
    const current=()=>this.current(g)&&this.opened()&&context===this.identity.delegationContext()&&
      epoch===this.membershipEpoch&&this.membershipRequestId()===requestId&&document.visibilityState==='visible';
    this.membershipRequestId.set(requestId);this.membershipStatus.set('loading');
    try{
      const result=await this.identity.privacyIdentityMembershipRead(requestId);
      if(!current())return;
      this.membershipAccess.set(result);this.membershipStatus.set('ready');
    }catch{if(current()){this.membershipAccess.set(null);this.membershipStatus.set('unavailable');}}
  }
  private clearRectification():void{
    ++this.rectificationEpoch;this.rectificationRequestId.set(null);this.rectificationReceipt.set(null);this.rectificationStatus.set('idle');
  }
  async toggleRectification(requestId:string):Promise<void>{
    if(!this.opened()||this.status()!=='ready'||this.busy()||
       !this.items().some(item=>item.requestId===requestId&&item.right==='rectify'&&item.category==='profile'))return;
    if(this.rectificationRequestId()===requestId){this.clearRectification();return;}
    this.clearNotice();
    const epoch=this.rectificationEpoch,g=this.generation,context=this.identity.delegationContext();
    const current=()=>this.current(g)&&this.opened()&&context===this.identity.delegationContext()&&
      epoch===this.rectificationEpoch&&this.rectificationRequestId()===requestId;
    this.rectificationRequestId.set(requestId);this.rectificationStatus.set('loading');
    try{
      const result=await this.identity.privacyRectificationReceipt(requestId);
      if(!current())return;
      this.rectificationReceipt.set(result);this.rectificationStatus.set('ready');
    }catch{if(current()){this.rectificationReceipt.set(null);this.rectificationStatus.set('unavailable');}}
  }
  private clearPhotoMinimization():void{
    ++this.photoMinimizationEpoch;this.photoMinimizationRequestId.set(null);this.photoMinimizationReceipt.set(null);this.photoMinimizationStatus.set('idle');
  }
  async togglePhotoMinimization(requestId:string):Promise<void>{
    if(!this.opened()||this.status()!=='ready'||this.busy()||
       !this.items().some(item=>item.requestId===requestId&&item.right==='erase'&&item.category==='profile'))return;
    if(this.photoMinimizationRequestId()===requestId){this.clearPhotoMinimization();return;}
    this.clearNotice();
    const epoch=this.photoMinimizationEpoch,g=this.generation,context=this.identity.delegationContext();
    const current=()=>this.current(g)&&this.opened()&&context===this.identity.delegationContext()&&
      epoch===this.photoMinimizationEpoch&&this.photoMinimizationRequestId()===requestId;
    this.photoMinimizationRequestId.set(requestId);this.photoMinimizationStatus.set('loading');
    try{
      const result=await this.identity.privacyPhotoMinimizationReceipt(requestId);
      if(!current())return;
      this.photoMinimizationReceipt.set(result);this.photoMinimizationStatus.set('ready');
    }catch{if(current()){this.photoMinimizationReceipt.set(null);this.photoMinimizationStatus.set('unavailable');}}
  }
  private clearPhotoRestriction():void{
    ++this.photoRestrictionEpoch;this.photoRestrictionRequestId.set(null);this.photoRestrictionReceipt.set(null);this.photoRestrictionStatus.set('idle');
  }
  async togglePhotoRestriction(requestId:string):Promise<void>{
    if(!this.opened()||this.status()!=='ready'||this.busy()||
       !this.items().some(item=>item.requestId===requestId&&item.right==='object'&&item.category==='profile'))return;
    if(this.photoRestrictionRequestId()===requestId){this.clearPhotoRestriction();return;}
    this.clearNotice();
    const epoch=this.photoRestrictionEpoch,g=this.generation,context=this.identity.delegationContext();
    const current=()=>this.current(g)&&this.opened()&&context===this.identity.delegationContext()&&
      epoch===this.photoRestrictionEpoch&&this.photoRestrictionRequestId()===requestId;
    this.photoRestrictionRequestId.set(requestId);this.photoRestrictionStatus.set('loading');
    try{
      const result=await this.identity.privacyPhotoRestrictionReceipt(requestId);
      if(!current())return;
      this.identity.rememberOwnPhotoRestriction(context);
      this.photoRestrictionReceipt.set(result);this.photoRestrictionStatus.set('ready');
    }catch{if(current()){this.photoRestrictionReceipt.set(null);this.photoRestrictionStatus.set('unavailable');}}
  }
  onVisibilityChange():void{
    if(document.visibilityState!=='visible')this.clearProfile();
  }
  async toggleProfile(requestId:string):Promise<void>{
    if(!this.opened()||this.status()!=='ready'||this.busy()||
       !this.items().some(item=>item.requestId===requestId&&item.right==='access'&&item.category==='profile'))return;
    if(this.profileRequestId()===requestId){this.clearProfile();return;}
    this.clearNotice();
    const epoch=this.profileEpoch,g=this.generation;
    const current=()=>this.current(g)&&this.opened()&&epoch===this.profileEpoch&&this.profileRequestId()===requestId;
    this.profileRequestId.set(requestId);this.profileStatus.set('loading');
    try{
      const result=await this.identity.privacyProfileAccess(requestId);
      if(!current())return;
      this.profileAccess.set(result);this.profileStatus.set('ready');
    }catch{if(current()){this.profileAccess.set(null);this.profileStatus.set('unavailable');}}
  }
  profileLanguage(value:PrivacyProfileAccess['language']):string{
    return value==='es-HN'?'Español (Honduras)':value==='es'?'Español':'Inglés';
  }
  async toggleNotice(requestId:string):Promise<void>{
    if(!this.opened()||this.status()!=='ready'||this.busy()||
       !this.items().some(item=>item.requestId===requestId))return;
    if(this.noticeRequestId()===requestId){this.clearNotice();return;}
    this.clearNotice();
    const epoch=this.noticeEpoch,g=this.generation;
    const current=()=>this.current(g)&&this.opened()&&epoch===this.noticeEpoch&&this.noticeRequestId()===requestId;
    this.noticeRequestId.set(requestId);this.noticeStatus.set('loading');
    try{
      const result=await this.identity.privacyNotice(requestId);
      if(!current())return;
      this.notice.set(result);this.noticeStatus.set('ready');
    }catch{if(current()){this.notice.set(null);this.noticeStatus.set('unavailable');}}
  }
  date(v:string):string{return identityDateLabel(v,this.identity.profile()?.timeZone);}
  choose(right:PrivacyRight):void{
    if(this.busy()||this.status()!=='ready'||!isPrivacyRight(right))return;
    this.clearNotice();this.dismiss();this.receipt.set(null);this.chosen.set(right);
    const g=this.generation;
    afterNextRender(()=>{
      if(this.current(g)&&this.chosen()===right&&!this.busy())this.review()?.open();
    },{injector:this.injector});
  }
  dismiss():void{
    if(this.expiryTimer)clearTimeout(this.expiryTimer);
    this.expiryTimer=undefined;this.intent=null;this.chosen.set(null);this.challenge.set(null);this.step.set(1);this.error.set('');
  }
  async prepare(event:Event):Promise<void>{
    event.preventDefault();
    const form=event.target,right=this.chosen();
    if(!(form instanceof HTMLFormElement)||!right||this.busy()||this.status()!=='ready'||!form.reportValidity())return;
    const fields=new FormData(form),category=fields.get('category'),reason=String(fields.get('reason')??'').trim();
    if(!isPrivacyCategory(category)||reason.length<8||reason.length>240||
       /[\u0000-\u001f\u007f]/.test(reason)||!/[\p{L}\p{N}]/u.test(reason)){
      this.error.set('Selecciona una categoría y escribe un detalle breve, sin códigos ni documentos sensibles.');return;
    }
    const intent:PrivacyIntent=Object.freeze({requestKey:crypto.randomUUID(),right,category,reason});
    const g=this.generation;
    this.busy.set(true);this.error.set('');
    try{
      const proof=await this.identity.privacyPrepare(intent);
      if(!this.current(g))return;
      this.intent=intent;this.challenge.set(proof);this.step.set(2);
      this.expiryTimer=setTimeout(()=>{
        if(!this.current(g))return;
        this.intent=null;this.challenge.set(null);this.error.set('La verificación caducó. Vuelve a preparar la solicitud.');
      },Math.max(0,Date.parse(proof.expiresAtUtc)-Date.now()));
    }catch{
      if(this.current(g)){this.intent=null;this.challenge.set(null);this.items.set([]);this.cursor.set(null);
        this.status.set('error');this.error.set('No se pudo preparar la solicitud. Cierra y actualiza tus solicitudes.');}
    }finally{if(this.current(g))this.busy.set(false);}
  }
  async confirm(event:Event):Promise<void>{
    event.preventDefault();
    const form=event.target,intent=this.intent,proof=this.challenge();
    if(!(form instanceof HTMLFormElement)||!intent||!proof||this.busy()||!form.reportValidity())return;
    const code=String(new FormData(form).get('code')??'');form.reset();
    if(!/^\d{6}$/.test(code)||Date.parse(proof.expiresAtUtc)<=Date.now()){
      this.error.set('La verificación no es válida o ha caducado.');return;
    }
    const g=this.generation;
    this.busy.set(true);this.error.set('');this.intent=null;this.challenge.set(null);
    if(this.expiryTimer)clearTimeout(this.expiryTimer);this.expiryTimer=undefined;
    try{
      const result=await this.identity.privacyConfirm(intent,proof.challenge,code);
      if(!this.current(g))return;
      if(result.right!==intent.right||result.category!==intent.category)throw new Error('privacy_invalid');
      this.receipt.set(result);this.busy.set(false);
      afterNextRender(()=>this.review()?.close(),{injector:this.injector});
      await this.load();
    }catch{
      if(this.current(g)){this.items.set([]);this.cursor.set(null);this.receipt.set(null);this.status.set('error');
        this.error.set('No se pudo confirmar el resultado. Consulta tus solicitudes antes de presentar otra.');}
    }finally{if(this.current(g))this.busy.set(false);}
  }
}
