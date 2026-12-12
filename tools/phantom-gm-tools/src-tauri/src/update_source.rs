use serde::Deserialize;

#[derive(Deserialize)]
pub struct UpdateSource {
    repository: String,
    branch: String,
}

pub struct GitHubSource {
    pub repo: String,
    pub branch: String,
}

impl UpdateSource {
    pub fn github(&self) -> Result<GitHubSource, String> {
        let invalid_repo = || "Introduce una URL HTTPS de un repositorio de GitHub.".to_string();
        let url = url::Url::parse(self.repository.trim()).map_err(|_| invalid_repo())?;
        if url.scheme() != "https"
            || url.host_str() != Some("github.com")
            || !url.username().is_empty()
            || url.password().is_some()
            || url.port().is_some()
            || url.query().is_some()
            || url.fragment().is_some()
        {
            return Err(invalid_repo());
        }
        let (owner, name) = url
            .path()
            .trim_matches('/')
            .split_once('/')
            .ok_or_else(invalid_repo)?;
        let name = name.strip_suffix(".git").unwrap_or(name);
        if owner.is_empty()
            || !owner.bytes().all(|c| c.is_ascii_alphanumeric() || c == b'-')
            || name.is_empty()
            || matches!(name, "." | "..")
            || !name.bytes().all(|c| c.is_ascii_alphanumeric() || b"-_.".contains(&c))
        {
            return Err(invalid_repo());
        }

        let branch = self.branch.trim();
        if branch.is_empty()
            || matches!(branch, "HEAD" | "@")
            || branch.starts_with('-')
            || branch.ends_with('.')
            || branch.contains("..")
            || branch.contains("@{")
            || branch.bytes().any(|c| c.is_ascii_control() || b" ~^:?*[\\".contains(&c))
            || branch
                .split('/')
                .any(|part| part.is_empty() || part.starts_with('.') || part.ends_with(".lock"))
        {
            return Err("Introduce un nombre de rama de Git válido.".to_string());
        }
        Ok(GitHubSource {
            repo: format!("{owner}/{name}"),
            branch: branch.to_string(),
        })
    }
}

impl GitHubSource {
    pub fn branch_url(&self) -> url::Url {
        let mut url = url::Url::parse(&format!("https://api.github.com/repos/{}/branches/", self.repo))
            .expect("validated GitHub repository");
        url.path_segments_mut()
            .expect("GitHub HTTPS URL")
            .pop_if_empty()
            .push(&self.branch);
        url
    }

    pub fn archive_url(&self, commit: &str) -> String {
        format!("https://codeload.github.com/{}/zip/{commit}", self.repo)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn uses_selected_fork_and_encodes_slash_in_branch() {
        let source = UpdateSource {
            repository: "https://github.com/JohnBourbon/Phantom.git".into(),
            branch: "JohnBourbon/fix-shop".into(),
        }
        .github()
        .unwrap();

        assert_eq!(
            source.branch_url().as_str(),
            "https://api.github.com/repos/JohnBourbon/Phantom/branches/JohnBourbon%2Ffix-shop"
        );
        assert_eq!(
            source.archive_url("8550b1d5e24e072ab1ebb4aad40ee0f322bdbf53"),
            "https://codeload.github.com/JohnBourbon/Phantom/zip/8550b1d5e24e072ab1ebb4aad40ee0f322bdbf53"
        );
    }

    #[test]
    fn rejects_non_repository_urls_and_invalid_refs() {
        for repository in [
            "https://github.com.example/owner/repo.git",
            "https://github.com/owner/repo/tree/main",
            "https://github.com/owner/.git",
        ] {
            assert!(UpdateSource {
                repository: repository.into(),
                branch: "main".into(),
            }
            .github()
            .is_err());
        }
        for branch in ["", "feature//shop", "feature/../main", "feature/shop.lock"] {
            assert!(UpdateSource {
                repository: "https://github.com/owner/repo".into(),
                branch: branch.into(),
            }
            .github()
            .is_err());
        }
    }
}
