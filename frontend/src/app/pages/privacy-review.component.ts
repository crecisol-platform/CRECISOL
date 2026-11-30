import {afterNextRender,ChangeDetectionStrategy,Component,effect,ElementRef,inject,Injector,OnDestroy,signal,untracked,viewChild} from '@angular/core';
import {IdentityApiService} from '../identity/identity-api.service';
import {identityDateLabel,identityReferenceLabel} from '../identity/identity-presentation';
import {privacyCategoryLabel,type PrivacyCategory} from '../identity/privacy-request-client.model';
import {reviewRightLabel,reviewCommandLabel,reviewOutcomeLabel,reviewIntent,type ReviewCandidate,type ReviewIntent,type ReviewReceipt,type ReviewOutcome} from '../identity/privacy-review-client.model';
import type {DelegationChallenge} from '../identity/delegation-client.model';
import {InstitutionalModalComponent} from '../ui/institutional-modal/institutional-modal.component';
import {InstitutionalStateComponent} from '../ui/institutional-system';
import {OperationFeedbackComponent} from '../ui/feedback/operation-feedback.component';

@Component({
  selector:'cs-privacy-review',standalone:true,changeDetection:ChangeDetectionStrategy.OnPush,
  imports:[InstitutionalModalComponent,InstitutionalStateComponent,OperationFeedbackComponent],
  host:{'[class.review-host-visible]':'available()'},
  templateUrl:'./privacy-review.component.html',styleUrl:'./privacy-review.component.css'
})
export class PrivacyReviewComponent implements OnDestroy{
  private readonly identity=inject(IdentityApiService);
  private readonly injector=inject(Injector);
  private readonly dialog=viewChild<InstitutionalModalComponent>('review');
  private readonly heading=viewChild<ElementRef<HTMLElement>>('queueHeading');
  readonly available=signal(false);
  readonly opened=signal(false);
  readonly status=signal<'idle'|'loading'|'ready'|'error'>('idle');
  readonly items=signal<readonly ReviewCandidate[]>([]);
  readonly cursor=signal<string|null>(null);
  readonly selected=signal<ReviewCandidate|null>(null);
  readonly challenge=signal<DelegationChallenge|null>(null);
  readonly receipt=signal<ReviewReceipt|null>(null);
  readonly busy=signal(false);
  readonly error=signal('');
  readonly step=signal(1);
  readonly rightLabel=reviewRightLabel;
  readonly categoryLabel=(category:PrivacyCategory):string=>category==='case-records'
    ?'Expedientes de la persona solicitante':privacyCategoryLabel(category);
  readonly commandLabel=reviewCommandLabel;
  readonly outcomeLabel=reviewOutcomeLabel;
  readonly reference=identityReferenceLabel;
  readonly steps=['Revisar evaluación','Confirmar con MFA'];
  private intent:ReviewIntent|null=null;
  private generation=0;
  private context=-1;
  private expiryTimer:ReturnType<typeof setTimeout>|undefined;
  private refreshOnClose=false;
  private destroyed=false;

  constructor(){
    effect(()=>{
      const state=this.identity.state(),context=this.identity.delegationContext();
      untracked(()=>{
        this.reset();
        this.context=context;
        if(state==='authenticated')void this.probe();
      });
    });
  }
  ngOnDestroy():void{this.destroyed=true;this.reset();}
  private current(g:number):boolean{
    return !this.destroyed&&g===this.generation&&this.identity.state()==='authenticated'&&
      this.context===this.identity.delegationContext();
  }
  private reset():void{
    ++this.generation;
    this.refreshOnClose=false;
    this.available.set(false);this.opened.set(false);this.status.set('idle');
    this.items.set([]);this.cursor.set(null);this.receipt.set(null);this.busy.set(false);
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
      const page=await this.identity.privacyReviewCatalog('start');
      // An empty successful catalog is not evidence of reviewer authority.
      // Discard the probe; the visible panel must fetch again when opened.
      if(this.current(g)&&(page.items.length>0||page.nextCursor!==null))this.available.set(true);
    }catch{/* Disabled, unauthorized, or malformed: no reviewer surface. */}
  }
  async toggle():Promise<void>{
    if(this.busy()||!this.available()||!this.current(this.generation))return;
    if(this.opened()){
      ++this.generation;this.opened.set(false);this.status.set('idle');
      this.items.set([]);this.cursor.set(null);this.receipt.set(null);this.clearReview();
      return;
    }
    this.opened.set(true);await this.load();
  }
  async load(cursor='start'):Promise<void>{
    if(!this.opened()||this.busy()||!this.current(this.generation))return;
    const g=++this.generation;
    this.items.set([]);this.cursor.set(null);this.status.set('loading');
    try{
      const page=await this.identity.privacyReviewCatalog(cursor);
      if(!this.current(g))return;
      this.items.set(page.items);this.cursor.set(page.nextCursor);this.status.set('ready');
    }catch{if(this.current(g)){this.receipt.set(null);this.status.set('error');}}
  }
  date(value:string):string{return identityDateLabel(value,this.identity.profile()?.timeZone);}
  explanation(outcome:ReviewOutcome):string{
    switch(outcome){
      case 'needs-evidence':return 'La evidencia disponible no permite completar la evaluación.';
      case 'deferred':return 'Existe una condición que impide continuar con la evaluación por ahora.';
      case 'not-applicable':return 'El servidor indica que el criterio evaluado no aplica a esta solicitud.';
      case 'further-review':return 'La solicitud puede continuar a revisión adicional; no se autoriza ejecutar cambios.';
    }
  }
  async choose(row:ReviewCandidate):Promise<void>{
    if(this.busy()||this.status()!=='ready'||!this.items().includes(row)||!this.current(this.generation))return;
    const g=++this.generation;
    this.clearReview();this.receipt.set(null);this.busy.set(true);
    try{
      const current=await this.identity.privacyReviewInspect(row.requestId);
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
    this.clearProof();this.selected.set(null);this.items.set([]);this.cursor.set(null);
    this.receipt.set(null);this.status.set('error');this.error.set(message);
  }
  async prepare(event:Event):Promise<void>{
    event.preventDefault();
    const selected=this.selected(),form=event.target;
    if(!selected||!(form instanceof HTMLFormElement)||!form.reportValidity()||this.busy()||
       this.status()!=='ready'||this.step()!==1||!this.current(this.generation))return;
    const intent=reviewIntent(selected),g=this.generation;
    this.busy.set(true);this.error.set('');
    try{
      const proof=await this.identity.privacyReviewPrepare(intent);
      if(!this.current(g))return;
      this.intent=intent;this.challenge.set(proof);this.step.set(2);
      this.expiryTimer=setTimeout(()=>{
        if(this.current(g))this.fail('La verificación caducó. Cierra y actualiza la bandeja antes de continuar.');
      },Math.max(0,Date.parse(proof.expiresAtUtc)-Date.now()));
    }catch{if(this.current(g))this.fail('La evaluación ya no está disponible. Cierra y actualiza la bandeja.');}
    finally{if(this.current(g))this.busy.set(false);}
  }
  async confirm(event:Event):Promise<void>{
    event.preventDefault();
    const form=event.target,intent=this.intent,proof=this.challenge();
    if(!(form instanceof HTMLFormElement)||!intent||!proof||this.busy()||
       !form.reportValidity()||!this.current(this.generation))return;
    const code=String(new FormData(form).get('code')??'');form.reset();
    if(!/^[0-9]{6}$/.test(code)||Date.parse(proof.expiresAtUtc)<=Date.now()){
      this.fail('La verificación no es válida o ha caducado. Cierra y actualiza la bandeja.');return;
    }
    const g=this.generation;
    this.busy.set(true);this.error.set('');this.clearProof();
    try{
      // A lost response may follow a commit. Never automatically retry MFA.
      const result=await this.identity.privacyReviewConfirm(intent,proof.challenge,code);
      if(!this.current(g))return;
      this.receipt.set(result);this.selected.set(null);this.items.set([]);this.cursor.set(null);
      this.status.set('idle');this.busy.set(false);this.refreshOnClose=true;
      afterNextRender(()=>{if(this.current(g))this.dialog()?.close();},{injector:this.injector});
    }catch{if(this.current(g))this.fail('No se pudo confirmar el resultado. Cierra y actualiza la bandeja antes de repetir una evaluación.');}
    finally{if(this.current(g))this.busy.set(false);}
  }
}
