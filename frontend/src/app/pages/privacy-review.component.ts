import {afterNextRender,ChangeDetectionStrategy,ChangeDetectorRef,Component,computed,effect,ElementRef,inject,Injector,input,OnDestroy,signal,untracked,viewChild} from '@angular/core';
import {IdentityApiService} from '../identity/identity-api.service';
import {identityDateLabel,identityReferenceLabel} from '../identity/identity-presentation';
import {privacyCategoryLabel,type PrivacyCategory} from '../identity/privacy-request-client.model';
import {reviewRightLabel,reviewCommandLabel,reviewOutcomeLabel,reviewIntent,type ReviewCandidate,type ReviewIntent,type ReviewReceipt,type ReviewOutcome} from '../identity/privacy-review-client.model';
import {noticePublicationIntent,privacyNoticeLabel,type NoticeCandidate,type NoticePublicationIntent,type PrivacyNoticeReceipt,
  profileResolverIntent,type ProfileResolverCandidate,type ProfileResolverReceipt,
  rectificationIntent,type RectificationCandidate,type RectificationReceipt,
  photoMinimizationIntent,type PhotoMinimizationCandidate,type PhotoMinimizationReceipt,
  photoRestrictionIntent,type PhotoRestrictionCandidate,type PhotoRestrictionReceipt,
  identityMembershipIntent,type IdentityMembershipCandidate,type IdentityMembershipReceipt} from '../identity/privacy-notice-client.model';
import type {DelegationChallenge} from '../identity/delegation-client.model';

type PrivacyCandidate=ReviewCandidate|NoticeCandidate|ProfileResolverCandidate|RectificationCandidate|PhotoMinimizationCandidate|PhotoRestrictionCandidate|IdentityMembershipCandidate;
type PrivacyWriteIntent=ReviewIntent|NoticePublicationIntent;
type PrivacyWriteReceipt=ReviewReceipt|PrivacyNoticeReceipt|ProfileResolverReceipt|RectificationReceipt|PhotoMinimizationReceipt|PhotoRestrictionReceipt|IdentityMembershipReceipt;
type PrivacyWorkflowMode='review'|'notice'|'profile'|'rectification'|'minimization'|'restriction'|'membership';
import {InstitutionalModalComponent} from '../ui/institutional-modal/institutional-modal.component';
import {InstitutionalStateComponent} from '../ui/institutional-system';
import {OperationFeedbackComponent} from '../ui/feedback/operation-feedback.component';

@Component({
  selector:'cs-privacy-review,cs-privacy-notice-resolver,cs-privacy-profile-resolver,cs-privacy-rectification-resolver,cs-privacy-photo-minimization-resolver,cs-privacy-photo-restriction-resolver,cs-privacy-identity-membership-resolver',standalone:true,changeDetection:ChangeDetectionStrategy.OnPush,
  imports:[InstitutionalModalComponent,InstitutionalStateComponent,OperationFeedbackComponent],
  host:{'[class.review-host-visible]':'available()','(window:pagehide)':'onPageHide()','(window:pageshow)':'onPageShow($event)'},
  templateUrl:'./privacy-review.component.html',styleUrl:'./privacy-review.component.css'
})
export class PrivacyReviewComponent implements OnDestroy{
  private readonly identity=inject(IdentityApiService);
  private readonly injector=inject(Injector);
  private readonly changeDetector=inject(ChangeDetectorRef);
  private readonly dialog=viewChild<InstitutionalModalComponent>('review');
  private readonly heading=viewChild<ElementRef<HTMLElement>>('queueHeading');
  readonly mode=input<PrivacyWorkflowMode>('review');
  readonly noticeMode=computed(()=>this.mode()==='notice');
  readonly profileMode=computed(()=>this.mode()==='profile');
  readonly rectificationMode=computed(()=>this.mode()==='rectification');
  readonly minimizationMode=computed(()=>this.mode()==='minimization');
  readonly restrictionMode=computed(()=>this.mode()==='restriction');
  readonly membershipMode=computed(()=>this.mode()==='membership');
  readonly publicationMode=computed(()=>this.mode()!=='review');
  readonly prefix=computed(()=>this.membershipMode()?'identity-membership-resolver':this.restrictionMode()?'photo-restriction-resolver':this.minimizationMode()?'photo-minimization-resolver':this.rectificationMode()?'rectification-resolver':this.profileMode()?'profile-resolver':this.noticeMode()?'notice-resolver':'review');
  readonly available=signal(false);
  readonly opened=signal(false);
  readonly status=signal<'idle'|'loading'|'ready'|'error'>('idle');
  readonly items=signal<readonly PrivacyCandidate[]>([]);
  readonly cursor=signal<string|null>(null);
  readonly pageNumber=signal(1);
  // A local page label, never a total or a claim of authority.
  readonly pageSummary=computed(()=>{
    if(this.status()!=='ready')return '';
    const count=this.items().length;
    const noun=this.membershipMode()?(count===1?'acceso a membresía disponible':'accesos a membresía disponibles'):this.restrictionMode()?(count===1?'oposición disponible':'oposiciones disponibles'):this.minimizationMode()?(count===1?'supresión disponible':'supresiones disponibles'):this.rectificationMode()?(count===1?'rectificación disponible':'rectificaciones disponibles'):this.profileMode()?(count===1?'acceso disponible':'accesos disponibles'):
      this.noticeMode()?(count===1?'aviso disponible':'avisos disponibles'):
      (count===1?'evaluación disponible':'evaluaciones disponibles');
    return `Página ${this.pageNumber()} · ${count} ${noun}`;
  });
  readonly selected=signal<PrivacyCandidate|null>(null);
  readonly challenge=signal<DelegationChallenge|null>(null);
  readonly receipt=signal<PrivacyWriteReceipt|null>(null);
  readonly busy=signal(false);
  readonly error=signal('');
  readonly step=signal(1);
  readonly rightLabel=reviewRightLabel;
  readonly categoryLabel=(category:PrivacyCategory):string=>category==='case-records'
    ?'Expedientes de la persona solicitante':privacyCategoryLabel(category);
  commandLabel(row:PrivacyCandidate):string{
    return 'command' in row?reviewCommandLabel(row.command):row.outcome==='further-review'?
      (row.right==='object'?'Restringir el uso ordinario de la fotografía':row.right==='erase'?'Retirar fotografía autorizada':row.right==='rectify'?'Ejecutar rectificación autorizada':row.category==='identity'?'Publicar acceso a la membresía':'Publicar acceso al perfil'):'Publicar aviso estructurado';
  }
  receiptLabel(row:PrivacyWriteReceipt):string{
    return 'effect' in row?(row.effect==='identity-membership-access'?'Se registró la versión autorizada de la membresía.':row.effect==='profile-photo-restriction'?'Se restringió el uso ordinario de la fotografía.':row.effect==='profile-photo-minimization'?'Se retiró únicamente la fotografía autorizada.':'El cambio autorizado se aplicó al perfil.'):'outcome' in row?reviewOutcomeLabel(row.outcome):row.status==='category-action-recorded'?
      'Versión autorizada registrada para consulta del titular.':privacyNoticeLabel(row.status);
  }
  receiptReference(row:PrivacyWriteReceipt):string{return 'eventId' in row?row.eventId:row.publicationId;}
  versions(row:PrivacyCandidate):readonly {label:string;value:string}[]{
    return 'command' in row?
      [{label:'Política',value:row.policyRevision},{label:'Evidencia',value:row.basisRevision},{label:'Autoridad',value:row.authorityRevision}]:
      [{label:'Plan',value:row.planRevision},{label:'Destinatario verificado',value:row.recipientRevision},
       {label:'Autoridad',value:row.authorityRevision},{label:'Ratificación',value:row.attestationRevision}];
  }
  readonly outcomeLabel=reviewOutcomeLabel;
  readonly reference=identityReferenceLabel;
  readonly steps=computed(()=>[this.membershipMode()?'Revisar acceso':this.restrictionMode()?'Revisar oposición':this.minimizationMode()?'Revisar supresión':this.rectificationMode()?'Revisar rectificación':this.profileMode()?'Revisar acceso':this.noticeMode()?'Revisar aviso':'Revisar evaluación','Confirmar con MFA']);
  private intent:PrivacyWriteIntent|null=null;
  private workflowMode:PrivacyWorkflowMode='review';
  private generation=0;
  private context=-1;
  private expiryTimer:ReturnType<typeof setTimeout>|undefined;
  private refreshOnClose=false;
  private destroyed=false;
  private suspended=false;

  constructor(){
    effect(()=>{
      const state=this.identity.state(),context=this.identity.delegationContext(),mode=this.mode();
      untracked(()=>{
        this.reset();
        this.context=context;this.workflowMode=mode;
        if(state==='authenticated'&&!this.suspended)void this.probe();
      });
    });
  }
  ngOnDestroy():void{this.destroyed=true;this.reset();}
  // A cached document must not keep private metadata, a pending MFA proof or a receipt.
  // Restoration starts a fresh authorization probe, never a replay of a write.
  onPageHide():void{
    if(this.destroyed)return;
    this.suspended=true;this.reset();
    // Do not depend on a later rendering turn before the browser freezes the document.
    this.changeDetector.detectChanges();
  }
  onPageShow(event:PageTransitionEvent):void{
    if(this.destroyed||!event.persisted)return;
    this.suspended=false;this.reset();
    this.context=this.identity.delegationContext();this.workflowMode=this.mode();
    if(this.identity.state()==='authenticated')void this.probe();
  }
  private current(g:number):boolean{
    return !this.destroyed&&!this.suspended&&g===this.generation&&this.identity.state()==='authenticated'&&
      this.context===this.identity.delegationContext()&&this.workflowMode===this.mode();
  }
  private reset():void{
    ++this.generation;
    this.refreshOnClose=false;
    this.available.set(false);this.opened.set(false);this.status.set('idle');
    this.items.set([]);this.cursor.set(null);this.pageNumber.set(1);this.receipt.set(null);this.busy.set(false);
    this.clearReview();
  }
  private clearProof():void{
    if(this.expiryTimer!==undefined)clearTimeout(this.expiryTimer);
    this.expiryTimer=undefined;this.intent=null;this.challenge.set(null);
  }
  private clearReview():void{
    this.clearProof();this.selected.set(null);this.error.set('');this.step.set(1);
  }
  private async probe():Promise<void>{
    const g=this.generation;
    try{
      const page=this.membershipMode()?await this.identity.privacyIdentityMembershipCatalog('start'):
        this.restrictionMode()?await this.identity.privacyPhotoRestrictionCatalog('start'):
        this.minimizationMode()?await this.identity.privacyPhotoMinimizationCatalog('start'):
        this.rectificationMode()?await this.identity.privacyRectificationCatalog('start'):
        this.profileMode()?await this.identity.privacyProfileResolverCatalog('start'):
        this.noticeMode()?await this.identity.privacyNoticeCatalog('start'):await this.identity.privacyReviewCatalog('start');
      // An empty successful catalog is not evidence of reviewer authority.
      // Discard the probe; the visible panel must fetch again when opened.
      if(this.current(g)&&(page.items.length>0||page.nextCursor!==null))this.available.set(true);
    }catch{/* Disabled, unauthorized, or malformed: no reviewer surface. */}
  }
  async toggle():Promise<void>{
    if(this.busy()||!this.available()||!this.current(this.generation))return;
    if(this.opened()){
      ++this.generation;this.opened.set(false);this.status.set('idle');
      this.items.set([]);this.cursor.set(null);this.pageNumber.set(1);this.receipt.set(null);this.clearReview();
      return;
    }
    this.opened.set(true);await this.load();
  }
  async load(cursor='start',moveFocus=false):Promise<void>{
    if(!this.opened()||this.busy()||this.status()==='loading'||!this.current(this.generation)||
       (cursor!=='start'&&cursor!==this.cursor()))return;
    const targetPage=cursor==='start'?1:this.pageNumber()+1;
    // Transfer focus before clearing the page, not after a delayed response.
    if(moveFocus)this.heading()?.nativeElement.focus({preventScroll:false});
    const g=++this.generation;
    this.clearReview();this.items.set([]);this.cursor.set(null);this.status.set('loading');
    try{
      const page=this.membershipMode()?await this.identity.privacyIdentityMembershipCatalog(cursor):
        this.restrictionMode()?await this.identity.privacyPhotoRestrictionCatalog(cursor):
        this.minimizationMode()?await this.identity.privacyPhotoMinimizationCatalog(cursor):
        this.rectificationMode()?await this.identity.privacyRectificationCatalog(cursor):
        this.profileMode()?await this.identity.privacyProfileResolverCatalog(cursor):
        this.noticeMode()?await this.identity.privacyNoticeCatalog(cursor):await this.identity.privacyReviewCatalog(cursor);
      if(!this.current(g))return;
      this.items.set(page.items);this.cursor.set(page.nextCursor);this.pageNumber.set(targetPage);this.status.set('ready');
    }catch{if(this.current(g)){this.pageNumber.set(1);this.receipt.set(null);this.status.set('error');}}
  }
  date(value:string):string{return identityDateLabel(value,this.identity.profile()?.timeZone);}
  explanation(outcome:ReviewOutcome):string{
    switch(outcome){
      case 'needs-evidence':return 'La evidencia disponible no permite completar la evaluación.';
      case 'deferred':return 'Existe una condición que impide continuar con la evaluación por ahora.';
      case 'not-applicable':return 'El servidor indica que el criterio evaluado no aplica a esta solicitud.';
      case 'further-review':return this.membershipMode()?
        'El servidor verificó el plan de acceso a la membresía. Solo el titular podrá consultar sus datos.':this.restrictionMode()?
        'El servidor verificó el propósito y la autorización para restringir el uso ordinario de la fotografía. Los datos conservados no se muestran.':this.minimizationMode()?
        'El servidor verificó el alcance y la fotografía opcional autorizada. No se muestran datos privados.':this.rectificationMode()?
        'El servidor verificó el plan y el reemplazo exacto autorizado. Los valores del perfil no se consultan ni editan desde esta bandeja.':this.profileMode()?
        'El servidor verificó el plan de acceso para esta versión. El titular consultará sus datos sin intervención del resolutor.':
        'La solicitud puede continuar a revisión adicional; no se autoriza ejecutar cambios.';
    }
  }
  async choose(row:PrivacyCandidate):Promise<void>{
    if(this.busy()||this.status()!=='ready'||!this.items().includes(row)||!this.current(this.generation))return;
    const g=++this.generation;
    this.clearReview();this.receipt.set(null);this.busy.set(true);
    try{
      const current=this.membershipMode()?await this.identity.privacyIdentityMembershipInspect(row.requestId):
        this.restrictionMode()?await this.identity.privacyPhotoRestrictionInspect(row.requestId):
        this.minimizationMode()?await this.identity.privacyPhotoMinimizationInspect(row.requestId):
        this.rectificationMode()?await this.identity.privacyRectificationInspect(row.requestId):
        this.profileMode()?await this.identity.privacyProfileResolverInspect(row.requestId):
        this.noticeMode()?await this.identity.privacyNoticeInspect(row.requestId):await this.identity.privacyReviewInspect(row.requestId);
      if(!this.current(g))return;
      if(current.requestId.toLowerCase()!==row.requestId.toLowerCase())throw new Error('privacy_review_invalid');
      this.selected.set(current);this.busy.set(false);
      afterNextRender(()=>{
        if(this.current(g)&&this.selected()===current&&!this.busy())this.dialog()?.open();
      },{injector:this.injector});
    }catch{if(this.current(g)){this.fail('');this.focusHeading();}}
    finally{if(this.current(g))this.busy.set(false);}
  }
  dismiss():void{
    const reload=this.refreshOnClose;
    this.refreshOnClose=false;
    this.clearReview();
    if(reload&&this.current(this.generation))void this.load();
    if(reload||this.status()==='error')this.focusHeading();
  }
  private focusHeading():void{
    const context=this.context;
    afterNextRender(()=>{
      if(!this.destroyed&&this.opened()&&context===this.identity.delegationContext()&&this.identity.state()==='authenticated')
        this.heading()?.nativeElement.focus({preventScroll:false});
    },{injector:this.injector});
  }
  private fail(message:string):void{
    this.clearProof();this.selected.set(null);this.items.set([]);this.cursor.set(null);this.pageNumber.set(1);
    this.receipt.set(null);this.status.set('error');this.error.set(message);
  }
  async prepare(event:Event):Promise<void>{
    event.preventDefault();
    const selected=this.selected(),form=event.target;
    if(!selected||!(form instanceof HTMLFormElement)||!form.reportValidity()||this.busy()||
       this.status()!=='ready'||this.step()!==1||!this.current(this.generation))return;
    if(this.mode()!==('command' in selected?'review':selected.outcome==='further-review'?(selected.right==='object'?'restriction':selected.right==='erase'?'minimization':selected.right==='rectify'?'rectification':selected.category==='identity'?'membership':'profile'):'notice'))return;
    const intent='command' in selected?reviewIntent(selected):selected.outcome==='further-review'?
      (selected.right==='object'?photoRestrictionIntent(selected):selected.right==='erase'?photoMinimizationIntent(selected):selected.right==='rectify'?rectificationIntent(selected):selected.category==='identity'?identityMembershipIntent(selected):profileResolverIntent(selected)):noticePublicationIntent(selected),g=this.generation;
    this.busy.set(true);this.error.set('');
    try{
      const proof='command' in intent?await this.identity.privacyReviewPrepare(intent):
        this.membershipMode()?await this.identity.privacyIdentityMembershipPrepare(intent):
        this.restrictionMode()?await this.identity.privacyPhotoRestrictionPrepare(intent):
        this.minimizationMode()?await this.identity.privacyPhotoMinimizationPrepare(intent):
        this.rectificationMode()?await this.identity.privacyRectificationPrepare(intent):
        this.profileMode()?await this.identity.privacyProfileResolverPrepare(intent):await this.identity.privacyNoticePrepare(intent);
      if(!this.current(g))return;
      this.intent=intent;this.challenge.set(proof);this.step.set(2);
      this.expiryTimer=setTimeout(()=>{
        if(this.current(g))this.fail('La verificación caducó. Cierra y actualiza la bandeja antes de continuar.');
      },Math.max(0,Date.parse(proof.expiresAtUtc)-Date.now()));
    }catch{if(this.current(g))this.fail(this.membershipMode()?'El acceso a membresía ya no está disponible. Cierra y actualiza la bandeja.':this.restrictionMode()?'La oposición ya no está disponible. Cierra y actualiza la bandeja.':this.minimizationMode()?'La supresión ya no está disponible. Cierra y actualiza la bandeja.':this.rectificationMode()?'La rectificación ya no está disponible. Cierra y actualiza la bandeja.':this.profileMode()?'El acceso ya no está disponible. Cierra y actualiza la bandeja.':
        this.noticeMode()?'El aviso ya no está disponible. Cierra y actualiza la bandeja.':'La evaluación ya no está disponible. Cierra y actualiza la bandeja.');}
    finally{if(this.current(g))this.busy.set(false);}
  }
  async confirm(event:Event):Promise<void>{
    event.preventDefault();
    const form=event.target,intent=this.intent,proof=this.challenge(),row=this.selected();
    if(!(form instanceof HTMLFormElement)||!intent||!proof||!row||this.busy()||
       !form.reportValidity()||!this.current(this.generation))return;
    const code=String(new FormData(form).get('code')??'');form.reset();
    if(!/^[0-9]{6}$/.test(code)||Date.parse(proof.expiresAtUtc)<=Date.now()){
      this.fail('La verificación no es válida o ha caducado. Cierra y actualiza la bandeja.');return;
    }
    const g=this.generation;
    this.busy.set(true);this.error.set('');this.clearProof();
    try{
      // A lost response may follow a commit. Never automatically retry MFA.
      let result:PrivacyWriteReceipt;
      if('command' in intent){
        if(this.mode()!=='review'||!('command' in row))throw new Error('privacy_review_invalid');
        result=await this.identity.privacyReviewConfirm(intent,proof.challenge,code);
      }else{
        if('command' in row)throw new Error('notice_publication_invalid');
        if(this.membershipMode()){
          if(row.outcome!=='further-review'||row.right!=='access'||row.category!=='identity')throw new Error('identity_membership_invalid');
          result=await this.identity.privacyIdentityMembershipConfirm(intent,proof.challenge,code);
        }else if(this.restrictionMode()){
          if(row.outcome!=='further-review'||row.right!=='object')throw new Error('photo_restriction_invalid');
          result=await this.identity.privacyPhotoRestrictionConfirm(intent,proof.challenge,code);
        }else if(this.minimizationMode()){
          if(row.outcome!=='further-review'||row.right!=='erase')throw new Error('photo_minimization_invalid');
          result=await this.identity.privacyPhotoMinimizationConfirm(intent,proof.challenge,code);
        }else if(this.rectificationMode()){
          if(row.outcome!=='further-review'||row.right!=='rectify')throw new Error('rectification_invalid');
          result=await this.identity.privacyRectificationConfirm(intent,proof.challenge,code);
        }else if(this.profileMode()){
          if(row.outcome!=='further-review'||row.right!=='access'||row.category!=='profile')throw new Error('profile_publication_invalid');
          result=await this.identity.privacyProfileResolverConfirm(intent,proof.challenge,code);
        }else{
          if(!this.noticeMode()||row.outcome==='further-review')throw new Error('notice_publication_invalid');
          result=await this.identity.privacyNoticeConfirm(intent,row.outcome,proof.challenge,code);
        }
      }
      if(!this.current(g))return;
      this.receipt.set(result);this.selected.set(null);this.items.set([]);this.cursor.set(null);
      this.status.set('idle');this.busy.set(false);this.refreshOnClose=true;
      afterNextRender(()=>{if(this.current(g))this.dialog()?.close();},{injector:this.injector});
    }catch{if(this.current(g))this.fail(this.restrictionMode()?'No se pudo confirmar el resultado. Cierra y actualiza la bandeja antes de repetir la oposición.':this.minimizationMode()?'No se pudo confirmar el resultado. Cierra y actualiza la bandeja antes de repetir la supresión.':this.rectificationMode()?'No se pudo confirmar el resultado. Cierra y actualiza la bandeja antes de repetir la rectificación.':this.publicationMode()?'No se pudo confirmar el resultado. Cierra y actualiza la bandeja antes de repetir la publicación.':'No se pudo confirmar el resultado. Cierra y actualiza la bandeja antes de repetir una evaluación.');}
    finally{if(this.current(g))this.busy.set(false);}
  }
}
