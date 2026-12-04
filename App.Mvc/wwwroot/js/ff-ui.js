(function(){
  var ICONS={success:'\u2713',error:'\u2715',warning:'!',info:'i'};
  function box(){var b=document.querySelector('.ff-toasts');if(!b){b=document.createElement('div');b.className='ff-toasts';document.body.appendChild(b);}return b;}
  function esc(s){var d=document.createElement('div');d.textContent=s==null?'':s;return d.innerHTML;}
  window.ffToast=function(type,title,msg,ms){
    ms=ms||5000;var t=document.createElement('div');t.className='ff-toast '+type;t.style.setProperty('--d',ms+'ms');
    t.innerHTML='<div class="ic">'+(ICONS[type]||'i')+'</div><div><b>'+esc(title)+'</b>'+(msg?'<span>'+esc(msg)+'</span>':'')+'</div><button class="x" aria-label="Close">\u2715</button><i class="bar"></i>';
    box().appendChild(t);t.getBoundingClientRect();setTimeout(function(){t.classList.add('show');},30);
    var done=false;function close(){if(done)return;done=true;t.classList.add('hide');setTimeout(function(){t.remove();},400);}
    t.querySelector('.x').onclick=close;setTimeout(close,ms);return t;
  };
  window.ffConfirm=function(o){return new Promise(function(res){
    var ov=document.createElement('div');ov.className='ff-ov';
    ov.innerHTML='<div class="ff-modal" role="dialog" aria-modal="true"><div class="big"><i class="bi bi-trash3"></i></div><h3>'+esc(o.title||'Are you sure?')+'</h3><p>'+(o.html||esc(o.message||'This action cannot be undone.'))+'</p><div class="row"><button class="c">'+esc(o.cancel||'Cancel')+'</button><button class="d">'+esc(o.ok||'Delete')+'</button></div></div>';
    document.body.appendChild(ov);ov.getBoundingClientRect();setTimeout(function(){ov.classList.add('show');},20);
    function end(v){document.removeEventListener('keydown',k);ov.classList.remove('show');setTimeout(function(){ov.remove();},250);res(v);}
    function k(e){if(e.key==='Escape')end(false);}document.addEventListener('keydown',k);
    ov.querySelector('.c').onclick=function(){end(false);};ov.querySelector('.d').onclick=function(){end(true);};
    ov.addEventListener('mousedown',function(e){if(e.target===ov)end(false);});ov.querySelector('.d').focus();
  });};
  /* Big deletes: <form data-ff-confirm="Delete IT?" data-ff-message="..."> */
  document.addEventListener('submit',function(e){
    var f=e.target;if(!f.matches||!f.matches('form[data-ff-confirm]')||f.dataset.ffDone)return;
    e.preventDefault();
    ffConfirm({title:f.dataset.ffConfirm,message:f.dataset.ffMessage,ok:f.getAttribute('data-ff-ok')}).then(function(ok){if(ok){f.dataset.ffDone='1';f.submit();}});
  },true);
  /* Small deletes: <form data-ff-inline> with a submit button; first click arms, then Yes/No */
  document.addEventListener('click',function(e){
    var b=e.target.closest&&e.target.closest('form[data-ff-inline] [type=submit]');
    if(!b)return;var f=b.form;if(f.dataset.ffArmed)return;
    e.preventDefault();var w=document.createElement('span');w.className='ff-inline armed';
    f.parentNode.insertBefore(w,f);w.appendChild(f);
    b.classList.add('ff-trig');
    var ask=document.createElement('span');ask.className='ff-ask';
    ask.innerHTML='Sure? <button type="button" class="y">Yes</button><button type="button" class="n">No</button>';
    w.appendChild(ask);f.dataset.ffArmed='1';
    function reset(){w.classList.remove('armed');ask.remove();delete f.dataset.ffArmed;}
    ask.querySelector('.y').onclick=function(){f.dataset.ffArmed='';f.submit();};
    ask.querySelector('.n').onclick=reset;setTimeout(function(){if(f.dataset.ffArmed)reset();},4000);
  },true);
  /* TempData bridge: <div data-ff-toast="success|error|warning|info" data-title=".." data-msg=".."> */
  document.addEventListener('DOMContentLoaded',function(){
    document.querySelectorAll('[data-ff-toast]').forEach(function(n,i){
      setTimeout(function(){ffToast(n.dataset.ffToast,n.dataset.title||n.textContent.trim(),n.dataset.msg||'');},250+i*180);n.style.display='none';});
  });
  /* Themed form validation: replaces the browser's native validation bubble.
     Controls still block submit exactly as before (required, pattern, min, max, minlength, type...).
     Optional hooks on a control: data-ff-msg="..." (any error) or data-ff-msg-required / -type / -pattern / -min / -max / -step / -minlength / -maxlength.
     Opt out per form with data-ff-native. Forms with novalidate (e.g. jQuery Validate pages) never fire 'invalid', so they are left alone. */
  (function(){
    var batch=false;
    var VOWEL=/^[aeiou]/i;
    function labelOf(el){
      var l=null;
      if(el.id){l=document.querySelector('label[for="'+(window.CSS&&CSS.escape?CSS.escape(el.id):el.id)+'"]');}
      if(!l&&el.closest){var w=el.closest('.mb-3,.form-group,.col-md-6,.col-12');if(w)l=w.querySelector('label');}
      if(!l)return '';
      var t=(l.textContent||'').replace(/[*:]/g,' ').replace(/\s+/g,' ').trim();
      t=t.replace(/\s+ID$/i,'');
      return t.toLowerCase();
    }
    function aOrAn(w){return (VOWEL.test(w)?'an ':'a ')+w;}
    function msgFor(el){
      var d=el.dataset||{},v=el.validity,tp=(el.type||'').toLowerCase();
      if(d.ffMsg)return d.ffMsg;
      if(v.valueMissing){
        if(d.ffMsgRequired)return d.ffMsgRequired;
        if(el.tagName==='SELECT'||tp==='radio'){var n=labelOf(el);return n?'Please select '+aOrAn(n)+'.':'Please select an option.';}
        if(tp==='checkbox')return 'Please tick this box to continue.';
        if(tp==='file')return 'Please choose a file.';
        return 'This field is required.';
      }
      if(v.typeMismatch){
        if(d.ffMsgType)return d.ffMsgType;
        if(tp==='email')return 'Enter a valid email address.';
        if(tp==='url')return 'Enter a valid URL, including https://';
        return 'Enter a valid value.';
      }
      if(v.badInput){
        if(d.ffMsgType)return d.ffMsgType;
        if(tp==='number')return 'Enter a valid number.';
        if(tp==='date'||tp==='datetime-local'||tp==='month'||tp==='week'||tp==='time')return 'Enter a valid date.';
        return 'Enter a valid value.';
      }
      if(v.rangeUnderflow)return d.ffMsgMin||('Value must be at least '+(el.min||'')+'.');
      if(v.rangeOverflow)return d.ffMsgMax||('Value must be at most '+(el.max||'')+'.');
      if(v.stepMismatch)return d.ffMsgStep||'Enter a valid value (check the number of decimals).';
      if(v.tooShort)return d.ffMsgMinlength||('Use at least '+el.minLength+' characters.');
      if(v.tooLong)return d.ffMsgMaxlength||('Use at most '+el.maxLength+' characters.');
      if(v.patternMismatch)return d.ffMsgPattern||el.title||'Enter a value in the requested format.';
      if(v.customError&&el.validationMessage)return el.validationMessage;
      return 'Please check this field.';
    }
    function hasOwnMessage(el){
      var n=el.nextElementSibling;
      while(n){
        if(n.matches&&n.matches('.field-validation-error')&&n.textContent.trim())return true;
        if(n.matches&&n.matches('input,select,textarea,.ff-field-err'))break;
        n=n.nextElementSibling;
      }
      return false;
    }
    function clear(el){
      if(!el||!el.classList)return;
      el.classList.remove('ff-invalid');el.removeAttribute('aria-invalid');
      var id=el.getAttribute('data-ff-err-id');
      if(id){var m=document.getElementById(id);if(m)m.remove();el.removeAttribute('data-ff-err-id');
        var db=el.getAttribute('aria-describedby');
        if(db){db=db.split(' ').filter(function(x){return x!==id;}).join(' ');if(db)el.setAttribute('aria-describedby',db);else el.removeAttribute('aria-describedby');}}
    }
    function clearForm(f){if(!f||!f.querySelectorAll)return;f.querySelectorAll('.ff-invalid').forEach(clear);}
    var uid=0;
    function show(el,text){
      clear(el);
      var m=document.createElement('div');m.className='ff-field-err';m.setAttribute('role','alert');
      m.id='ff-err-'+(++uid);m.innerHTML='<i class="bi bi-exclamation-circle"></i><span></span>';
      m.lastChild.textContent=text;
      var tp=(el.type||'').toLowerCase(),anchor=el;
      if(tp==='radio'||tp==='checkbox'){
        var w=el.closest('.mb-3,.form-group,.col-md-6,.col-12')||el.parentNode;w.appendChild(m);
      }else{
        var ig=el.closest&&el.closest('.input-group');if(ig)anchor=ig;
        anchor.parentNode.insertBefore(m,anchor.nextSibling);
      }
      el.classList.add('ff-invalid');el.setAttribute('aria-invalid','true');el.setAttribute('data-ff-err-id',m.id);
      var db=el.getAttribute('aria-describedby');el.setAttribute('aria-describedby',(db?db+' ':'')+m.id);
    }
    document.addEventListener('invalid',function(e){
      var el=e.target;if(!el||!el.form||el.form.hasAttribute('data-ff-native'))return;
      e.preventDefault();
      if(!hasOwnMessage(el))show(el,msgFor(el));
      if(!batch){
        batch=true;
        try{el.focus({preventScroll:true});}catch(x){}
        try{el.scrollIntoView({block:'center',behavior:'smooth'});}catch(x){}
        setTimeout(function(){batch=false;},0);
      }
    },true);
    function onEdit(e){
      var el=e.target;if(!el||!el.classList)return;
      if((el.type||'')==='radio'&&el.name&&el.form){
        el.form.querySelectorAll('input[type=radio]').forEach(function(r){if(r.name===el.name)clear(r);});
      }else clear(el);
    }
    document.addEventListener('input',onEdit,true);
    document.addEventListener('change',onEdit,true);
    document.addEventListener('submit',function(e){clearForm(e.target);},false);
    document.addEventListener('reset',function(e){clearForm(e.target);},false);
  })();
})();

window.togglePasswordVisibility = function (inputId, iconId) {
    const input = document.getElementById(inputId);
    const icon = document.getElementById(iconId);
    if (!input || !icon) return;

    if (input.type === 'password') {
        input.type = 'text';
        icon.className = 'bi bi-eye-slash';
    } else {
        input.type = 'password';
        icon.className = 'bi bi-eye';
    }
};