<template>
  <AclDialog
    :visible="open"
    title="重置密码"
    :subtitle="subtitle"
    icon="fluent:key-reset-20-regular"
    width="460px"
    confirm-text="重置"
    @close="dismiss"
    @confirm="confirm">
    <div class="acl-reset-pwd">
      <label class="acl-reset-pwd__label" for="acl-reset-pwd-new">新密码</label>
      <fluent-text-input
        id="acl-reset-pwd-new"
        class="acl-reset-pwd__input"
        type="password"
        :value="newPassword"
        placeholder="请输入新密码"
        autocomplete="new-password"
        @input="onNewInput">
      </fluent-text-input>

      <label class="acl-reset-pwd__label" for="acl-reset-pwd-confirm">确认新密码</label>
      <fluent-text-input
        id="acl-reset-pwd-confirm"
        class="acl-reset-pwd__input"
        type="password"
        :value="confirmPassword"
        placeholder="请再次输入新密码"
        autocomplete="new-password"
        @input="onConfirmInput">
      </fluent-text-input>

      <label class="acl-reset-pwd__check">
        <input type="checkbox" :checked="mustChangePassword" @change="onMustChange" />
        <span>下次登录必须修改密码</span>
      </label>

      <p class="acl-reset-pwd__hint">密码长度、复杂度按「登录安全设置」校验；重置后该用户的现有登录会立即失效。</p>
    </div>
  </AclDialog>
</template>

<script>
import AclDialog from '/_content/ACLPlugins.Core/vue-components/AclDialog.vue';

export default {
  name: 'ResetUserPasswordDialog',
  components: { AclDialog },
  props: {
    userCode: { type: String, default: '' },
    userName: { type: String, default: '' },
    onConfirmed: { type: Function, default: null },
    onRequestClose: { type: Function, default: null }
  },
  data() {
    return { open: true, newPassword: '', confirmPassword: '', mustChangePassword: true };
  },
  computed: {
    subtitle() {
      const who = [this.userCode, this.userName].filter(Boolean).join(' / ');
      return who ? `用户：${who}` : '';
    }
  },
  methods: {
    onNewInput(e) {
      this.newPassword = e && e.target ? e.target.value : '';
    },
    onConfirmInput(e) {
      this.confirmPassword = e && e.target ? e.target.value : '';
    },
    onMustChange(e) {
      this.mustChangePassword = !!(e && e.target && e.target.checked);
    },
    confirm() {
      const pwd = this.newPassword || '';
      if (!pwd.trim()) {
        this.$toast?.error('请输入新密码。');
        return;
      }
      if (pwd !== this.confirmPassword) {
        this.$toast?.error('两次输入的密码不一致。');
        return;
      }
      this.onConfirmed?.({ newPassword: pwd, mustChangePassword: this.mustChangePassword });
      this.onRequestClose?.();
    },
    dismiss() {
      this.open = false;
      this.onRequestClose?.();
    }
  }
};
</script>

<style scoped>
.acl-reset-pwd {
  display: flex;
  flex-direction: column;
  gap: var(--acl-gap-sm);
}
.acl-reset-pwd__label {
  color: var(--acl-color-text-secondary);
  font-size: var(--acl-font-size-base);
}
.acl-reset-pwd__input {
  width: 100%;
  margin-bottom: var(--acl-gap-sm);
}
.acl-reset-pwd__check {
  display: inline-flex;
  align-items: center;
  gap: var(--acl-gap-xs);
  color: var(--acl-color-text-primary);
  font-size: var(--acl-font-size-base);
  cursor: pointer;
}
.acl-reset-pwd__hint {
  margin: 0;
  color: var(--acl-color-text-muted);
  font-size: var(--acl-font-size-sm);
}
</style>
