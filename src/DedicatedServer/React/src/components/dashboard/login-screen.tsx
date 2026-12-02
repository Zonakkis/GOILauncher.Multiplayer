import { useState, type FormEvent } from "react";
import { LoaderCircle } from "lucide-react";
import { login } from "@/api/client";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

interface LoginScreenProps {
  notice: string | null;
  onLogin: (token: string) => void;
}

export function LoginScreen({ notice, onLogin }: LoginScreenProps) {
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const trimmedUser = username.trim();
    if (!trimmedUser || !password) {
      setError("请输入用户名和密码");
      return;
    }

    setSubmitting(true);
    setError(null);
    try {
      const result = await login({ username: trimmedUser, password });
      onLogin(result.token);
    } catch (err) {
      setError(err instanceof Error ? err.message : "无法连接到服务器");
    } finally {
      setSubmitting(false);
    }
  }

  const feedback = error ?? notice;

  return (
    <div className="login-shell">
      <form className="login-card" onSubmit={handleSubmit} noValidate>
        {feedback ? (
          <div className="login-error" role="alert">
            {feedback}
          </div>
        ) : null}

        <div className="login-field">
          <label htmlFor="login-username">用户名</label>
          <Input
            id="login-username"
            type="text"
            value={username}
            onChange={(event) => setUsername(event.target.value)}
            placeholder="请输入用户名"
            autoComplete="username"
            autoFocus
            disabled={submitting}
          />
        </div>

        <div className="login-field">
          <label htmlFor="login-password">密码</label>
          <Input
            id="login-password"
            type="password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            placeholder="请输入密码"
            autoComplete="current-password"
            disabled={submitting}
          />
        </div>

        <Button
          type="submit"
          className="login-submit"
          disabled={submitting || !username.trim() || !password}
        >
          {submitting ? (
            <>
              <LoaderCircle className="loading-icon" aria-hidden="true" />
              登录中…
            </>
          ) : (
            "登录"
          )}
        </Button>
      </form>
    </div>
  );
}
