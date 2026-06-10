# GitHub 部署指南

## 准备工作

### 1. 在 GitHub 上创建仓库

1. 登录 [GitHub](https://github.com)
2. 点击右上角 **New** 创建新仓库
3. 填写仓库信息：
   - **Repository name**: `rdpp`（或自定义名称）
   - **Description**: 远程桌面服务端项目
   - 选择 **Public** 或 **Private**
   - 不要勾选 "Add a README file"（已有）
   - 不要勾选 "Add .gitignore"（已创建）
   - 点击 **Create repository**

### 2. 安装 Git

确保已安装 Git：

```bash
git --version
```

如果未安装，请从 [git-scm.com](https://git-scm.com/downloads) 下载安装。

---

## 部署步骤

### 步骤 1：初始化本地仓库

打开 PowerShell，进入项目目录：

```powershell
cd C:\Users\Administrator\Desktop\rdpp
git init
```

### 步骤 2：配置用户信息

```powershell
git config user.name "Your Name"
git config user.email "your.email@example.com"
```

### 步骤 3：添加远程仓库地址

将 `<your-username>` 替换为你的 GitHub 用户名：

```powershell
git remote add origin https://github.com/<your-username>/rdpp.git
```

### 步骤 4：添加文件并提交

```powershell
# 添加所有文件（会自动忽略 .gitignore 中的文件）
git add .

# 查看状态确认
git status

# 提交到本地仓库
git commit -m "Initial commit: Remote Desktop Server project"
```

### 步骤 5：推送到 GitHub

```powershell
git push -u origin main
```

如果提示输入用户名密码，使用你的 GitHub 账号登录。

---

## 后续操作

### 更新代码后推送

```powershell
git add .
git commit -m "Update: 描述你的更改"
git push
```

### 拉取远程更新

```powershell
git pull origin main
```

---

## 分支管理建议

### 创建功能分支

```powershell
git checkout -b feature/new-feature
# 开发完成后
git add .
git commit -m "Feature: 添加新功能"
git push origin feature/new-feature
```

### 合并到主分支

在 GitHub 上创建 Pull Request，或本地合并：

```powershell
git checkout main
git merge feature/new-feature
git push origin main
```

---

## 注意事项

1. **敏感信息**：确保不要将密码、密钥等敏感信息提交到仓库
2. **大型文件**：使用 `.gitignore` 排除大文件（如 DLL、日志）
3. **NuGet 包**：不要提交 `packages/` 目录，使用 NuGet 还原
4. **构建输出**：不要提交 `bin/` 和 `obj/` 目录

---

## 部署成功验证

1. 访问 `https://github.com/<your-username>/rdpp`
2. 确认所有文件已上传
3. 确认 README.md 正确显示

---

## 常见问题

### Q: 推送时提示权限不足

**A**: 确保使用正确的 GitHub 账号，或使用 SSH 密钥认证。

### Q: 中文文件名乱码

**A**: 确保已配置 `.gitattributes`，并设置：
```powershell
git config core.quotepath false
```

### Q: 提交大文件失败

**A**: 使用 `.gitignore` 排除大文件，或使用 Git LFS（Large File Storage）。
