/*
 * Termos de uso, política de privacidade e acordo de tratamento de dados (LGPD) da Vitta (#20).
 * TEXTO MODELO: precisa da revisão de um advogado antes de valer para clientes pagantes (CNPJ, foro, prazos).
 * Mudou o texto? Troque LEGAL_VERSION no core e LegalDocuments.CurrentVersion na API: as corretoras aceitam de novo.
 */

export type LegalDoc = 'termos' | 'privacidade' | 'tratamento-de-dados';

export interface LegalSection {
  title: string;
  paragraphs: string[];
}

export interface LegalText {
  title: string;
  summary: string;
  sections: LegalSection[];
}

const CONTACT = 'vitta.corretoras@gmail.com';

export const LEGAL_TEXTS: Record<LegalDoc, LegalText> = {
  termos: {
    title: 'Termos de uso',
    summary: 'As regras para usar o Vitta: o que oferecemos, o que esperamos da corretora, pagamento, cancelamento e responsabilidades.',
    sections: [
      { title: '1. Quem somos e o que é o Vitta', paragraphs: [
        'O Vitta é um software online (SaaS) de gestão de carteira para corretoras de seguros de vida, oferecido pela Vitta ("nós"). Contato: ' + CONTACT + '.',
        'Ao criar a conta ou aceitar uma proposta, a corretora ("você") concorda com estes termos, com a política de privacidade e com o acordo de tratamento de dados.',
      ] },
      { title: '2. Conta e acesso', paragraphs: [
        'A conta é da corretora. O administrador cadastra os usuários e responde pelo uso que eles fazem do sistema.',
        'Cada usuário tem login próprio e deve manter a senha em sigilo. Avise-nos se suspeitar de acesso indevido.',
        'As informações do cadastro devem ser verdadeiras e mantidas atualizadas.',
      ] },
      { title: '3. Teste grátis e planos', paragraphs: [
        'O teste grátis dura o prazo informado no cadastro ou na proposta, com todos os recursos liberados. Depois dele valem os recursos do plano escolhido.',
        'Os planos têm limites de apólices ativas e de usuários. Passar do limite não bloqueia o uso: avisamos e sugerimos o plano adequado.',
        'Preços, implantação e condições especiais (como preço de fundador) são os da proposta ou da página de preços vigente na contratação.',
      ] },
      { title: '4. Pagamento e atraso', paragraphs: [
        'A assinatura é cobrada por mês ou por ano, por Pix, boleto ou cartão, por meio do nosso parceiro de pagamentos.',
        'Com fatura vencida, mostramos um aviso. Se o atraso passar do prazo informado no sistema (hoje, 10 dias), o acesso fica somente para consulta até o pagamento. Nenhum dado é apagado por atraso.',
        'Os preços podem ser reajustados uma vez por ano, com aviso de pelo menos 30 dias. Condições garantidas por prazo (como preço de fundador) são respeitadas até o fim desse prazo.',
      ] },
      { title: '5. Cancelamento e seus dados', paragraphs: [
        'Você pode cancelar a qualquer momento em Meu plano. Antes de cancelar, e também depois, você pode exportar todos os dados da corretora.',
        'Após o cancelamento, a conta fica somente para consulta. A pedido da corretora, eliminamos os dados em até 30 dias, salvo o que a lei obrigar a guardar.',
        'Valores já pagos não são devolvidos de forma proporcional, salvo previsão em contrário na proposta ou na lei.',
      ] },
      { title: '6. Uso adequado', paragraphs: [
        'É proibido usar o Vitta para fins ilegais, enviar conteúdo de terceiros sem autorização, tentar acessar dados de outras corretoras ou prejudicar o funcionamento do serviço.',
        'A corretora é responsável pelos dados que coloca no sistema e por ter base legal para tratá-los (por exemplo, os dados dos seus segurados).',
        'Textos e análises gerados com inteligência artificial são apoio à decisão: revise antes de usar com clientes.',
      ] },
      { title: '7. Disponibilidade e suporte', paragraphs: [
        'Trabalhamos para manter o Vitta no ar o tempo todo, com backup diário, mas podem ocorrer paradas para manutenção ou por falhas de terceiros. Avisamos as manutenções planejadas sempre que possível.',
        'O suporte é feito por e-mail e WhatsApp, em horário comercial.',
      ] },
      { title: '8. Responsabilidades', paragraphs: [
        'O Vitta organiza e analisa informações; as decisões comerciais e o atendimento aos segurados são da corretora.',
        'Não respondemos por lucros cessantes ou danos indiretos. Nossa responsabilidade total fica limitada ao valor pago pela corretora nos 12 meses anteriores ao fato, salvo dolo ou o que a lei não permitir limitar.',
      ] },
      { title: '9. Propriedade intelectual', paragraphs: [
        'O software, a marca Vitta e os materiais do sistema são nossos. Os dados da corretora são da corretora.',
      ] },
      { title: '10. Mudanças e foro', paragraphs: [
        'Podemos atualizar estes termos. Mudanças relevantes são avisadas no sistema e pedem novo aceite.',
        'Vale a lei brasileira. Fica eleito o foro da comarca da sede da Vitta, salvo regra legal em contrário.',
      ] },
    ],
  },
  privacidade: {
    title: 'Política de privacidade',
    summary: 'Quais dados pessoais tratamos, para quê, com quem compartilhamos, por quanto tempo e como exercer seus direitos (LGPD).',
    sections: [
      { title: '1. Quem é o responsável', paragraphs: [
        'Para os dados das pessoas que usam o Vitta (administradores e usuários das corretoras) e dos contatos comerciais, a Vitta é a controladora.',
        'Para os dados que a corretora coloca no sistema sobre os clientes dela (segurados, indicados, prospects), a corretora é a controladora e a Vitta é a operadora, conforme o acordo de tratamento de dados.',
        'Encarregado (DPO) e canal para pedidos: ' + CONTACT + '.',
      ] },
      { title: '2. Dados que tratamos', paragraphs: [
        'Cadastro: nome, e-mail, celular, cargo/perfil, nome e dados da corretora, CPF ou CNPJ de quem paga a assinatura.',
        'Uso: registros de acesso (data, hora, IP, navegador), ações importantes no sistema (auditoria) e preferências.',
        'Pagamento: situação das faturas. Dados de cartão são digitados direto no parceiro de pagamentos; o Vitta não os recebe nem guarda.',
        'Dados da carteira da corretora (segurados, apólices, comissões): tratados só para prestar o serviço à corretora.',
      ] },
      { title: '3. Para que usamos', paragraphs: [
        'Prestar o serviço contratado (execução de contrato): login, carteira, importações, análises, e-mails do sistema.',
        'Cobrança e obrigações legais e fiscais (cumprimento de obrigação legal).',
        'Segurança, prevenção a fraudes e melhoria do serviço (legítimo interesse), sempre de forma proporcional.',
        'Comunicações comerciais da Vitta só com consentimento ou quando você já é cliente, com opção de sair a qualquer momento.',
      ] },
      { title: '4. Com quem compartilhamos', paragraphs: [
        'Hospedagem em nuvem (Oracle Cloud) e backup.',
        'Envio de e-mails (Google/Gmail).',
        'Pagamentos e notas fiscais (Asaas).',
        'Inteligência artificial (provedores contratados pela Vitta, como Anthropic, OpenAI ou Google), apenas com os dados necessários para a análise pedida, conforme os termos de uso de API desses provedores.',
        'Redes sociais (Meta e Google), somente quando a corretora conecta as contas dela para publicar.',
        'Autoridades, quando a lei ou uma ordem judicial exigir. Não vendemos dados pessoais.',
        'Alguns desses fornecedores podem tratar dados fora do Brasil, com as garantias exigidas pela LGPD.',
      ] },
      { title: '5. Por quanto tempo guardamos', paragraphs: [
        'Enquanto a conta estiver ativa. Depois do cancelamento, a conta fica para consulta e os dados são eliminados a pedido em até 30 dias, salvo os que a lei obriga a guardar (como registros fiscais e de acesso).',
        'Cópias de backup são substituídas automaticamente em até 14 dias.',
      ] },
      { title: '6. Seus direitos', paragraphs: [
        'Você pode pedir confirmação de tratamento, acesso, correção, anonimização, portabilidade, eliminação, informação sobre compartilhamento e revogação de consentimento, pelo e-mail ' + CONTACT + '. Respondemos em até 15 dias.',
        'Se o pedido for sobre dados de segurados de uma corretora, encaminhamos à corretora, que é a controladora desses dados.',
        'Você também pode reclamar à Autoridade Nacional de Proteção de Dados (ANPD).',
      ] },
      { title: '7. Segurança', paragraphs: [
        'Conexão criptografada (HTTPS), senhas guardadas com hash, separação dos dados de cada corretora, chaves de acesso a terceiros cifradas, backup diário e registro das ações importantes.',
        'Nenhum sistema é 100% seguro. Em caso de incidente relevante, avisamos os afetados e a ANPD conforme a lei.',
      ] },
      { title: '8. Cookies', paragraphs: [
        'Usamos armazenamento local do navegador para manter você conectado e lembrar preferências, e uma ferramenta de estatística de acesso. Você pode limpar esses dados no navegador.',
      ] },
      { title: '9. Mudanças', paragraphs: [
        'Esta política pode ser atualizada. A versão vigente fica sempre nesta página, com a data no topo.',
      ] },
    ],
  },
  'tratamento-de-dados': {
    title: 'Acordo de tratamento de dados (LGPD)',
    summary: 'Como a Vitta trata, como operadora, os dados pessoais dos clientes da corretora (segurados, indicados e prospects).',
    sections: [
      { title: '1. Papéis', paragraphs: [
        'A corretora é a controladora dos dados pessoais dos clientes dela que coloca no Vitta. A Vitta é a operadora e trata esses dados só para prestar o serviço, seguindo as instruções da corretora dadas pelo próprio sistema e por este acordo.',
        'A corretora garante que tem base legal para tratar e compartilhar esses dados com a Vitta (por exemplo, execução do contrato de seguro e legítimo interesse) e que informa seus clientes sobre isso.',
      ] },
      { title: '2. O que a Vitta faz com os dados', paragraphs: [
        'Guarda, organiza, importa planilhas, calcula indicadores, gera análises (inclusive com inteligência artificial), envia e-mails pedidos pela corretora e publica nas redes conectadas.',
        'A Vitta não usa os dados da corretora para outros fins, não os vende e não os mistura com dados de outras corretoras.',
      ] },
      { title: '3. Confidencialidade e acesso', paragraphs: [
        'Só pessoas da equipe Vitta que precisam (suporte e manutenção) acessam os dados, com dever de sigilo. O acesso de suporte à conta da corretora é registrado com o motivo.',
      ] },
      { title: '4. Suboperadores', paragraphs: [
        'A corretora autoriza os suboperadores listados na política de privacidade (nuvem, e-mail, pagamentos, inteligência artificial e redes sociais conectadas). A Vitta exige deles proteção equivalente e avisa a corretora, pelo sistema ou por e-mail, sobre trocas relevantes.',
      ] },
      { title: '5. Segurança', paragraphs: [
        'A Vitta mantém medidas técnicas e administrativas adequadas: criptografia na transmissão, separação por corretora, controle de acesso por perfil, senhas com hash, backup diário e registro de ações.',
      ] },
      { title: '6. Incidentes', paragraphs: [
        'A Vitta avisa a corretora sem demora injustificada, em até 48 horas depois de confirmar um incidente que afete dados dela, com o que se sabe e as medidas tomadas, para que a corretora cumpra suas obrigações com os titulares e a ANPD.',
      ] },
      { title: '7. Direitos dos titulares', paragraphs: [
        'A Vitta ajuda a corretora a atender pedidos dos titulares (acesso, correção, eliminação, portabilidade) pelas ferramentas do sistema, como edição, exclusão e exportação, e encaminha à corretora os pedidos que receber diretamente.',
      ] },
      { title: '8. Fim do contrato', paragraphs: [
        'A corretora pode exportar todos os dados a qualquer momento. Após o cancelamento, a conta fica para consulta e, a pedido da corretora, a Vitta elimina os dados em até 30 dias (os backups expiram em até 14 dias), salvo obrigação legal de guarda.',
      ] },
      { title: '9. Auditoria', paragraphs: [
        'A pedido, com antecedência razoável, a Vitta informa as medidas de segurança adotadas e responde a questionários de conformidade.',
      ] },
    ],
  },
};
