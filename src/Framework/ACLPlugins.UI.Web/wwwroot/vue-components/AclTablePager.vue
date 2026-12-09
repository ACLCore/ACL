<template>
  <div class="acl-table-pager">
    <span v-if="cappedLabel" class="acl-table-pager__total">{{ cappedLabel }}</span>
    <vxe-pager size="mini" transfer :current-page="pageIndex" :page-size="pageSize" :total="total" :page-sizes="pageSizes"
      :layouts="layouts" @page-change="$emit('page-change',$event)" />
  </div>
</template>
<script>
const ALL_LAYOUTS=['Total','PrevPage','JumpNumber','NextPage','Sizes','FullJump'];
export default {name:'AclTablePager',props:{pageIndex:{type:Number,default:1},pageSize:{type:Number,default:20},total:{type:Number,default:0},totalCapped:{type:Boolean,default:false},pageSizes:{type:Array,default:()=>[10,20,50,100,200]}},emits:['page-change'],
  computed:{
    layouts(){return this.totalCapped?ALL_LAYOUTS.filter(l=>l!=='Total'):ALL_LAYOUTS;},
    cappedLabel(){
      if(!this.totalCapped) return '';
      const t=typeof this.t==='function'?this.t:((msg,a0)=>String(msg).replace('{0}',a0));
      return t('共 {0}+ 条记录',this.total);
    }
  }};
</script>
<style scoped>
.acl-table-pager{display:flex;align-items:center;justify-content:flex-end;gap:8px;}
.acl-table-pager__total{font-size:var(--acl-font-size-base, 12px);color:var(--acl-color-text-secondary);white-space:nowrap;}
</style>
