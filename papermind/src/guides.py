from reportlab.pdfgen import canvas
from reportlab.pdfbase import pdfmetrics as fm
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.lib.colors import HexColor
from pathlib import Path
for key,name in [('zh','Deng'),('zb','Dengb')]:
    fm.registerFont(TTFont(key,'C:/Windows/Fonts/'+name+'.ttf'))
ink='#162744'; dim='#506177'; line='#dce1ec'; light='#eff2fb'
W,H=560,734
def txt(x,y,s,n=13,f='zh',c=ink,right=False):
    F.setFont(f,n);F.setFillColor(HexColor(c))
    assert fm.stringWidth(s,f,n)<=(x-30 if right else W-30-x)+1,(s,fm.stringWidth(s,f,n))
    (F.drawRightString if right else F.drawString)(x,H-y,s)
def rect(x,y,w,h,c,r=0):
    F.setFillColor(HexColor(c));F.roundRect(x,H-y-h,w,h,r,0,1)
def rule(y):rect(37,y,486,.8,line)
def block(y,num,title,lines):
    txt(37,y,num,10,'Helvetica-Bold',a)
    txt(64,y,title,15,'zb',ink)
    for j,s in enumerate(lines):txt(64,y+25+j*21,s,13,'zh',dim)
def top(p,sub):
    rect(37,31,17,17,a,4);rect(42,36,2,8,'#ffffff');rect(46,36,4,6,'#ffffff')
    txt(62,44,'PAPER MIND    /    READING NOTES',9.5,'Helvetica-Bold',a)
    txt(523,44,'摘要导读   /   非论文全文',11,'zh',dim,True);rule(60)
    txt(37,88,source.upper(),10,'Helvetica-Bold',a)
    txt(37,130,sub,25,'zb')
    rule(665)
    txt(37,687,'DOI   '+doi,10,'Helvetica',dim)
    txt(37,704,'PubMed   /   '+pmid,10,'Helvetica',dim)
    txt(523,692,'0%d     /     02'%p,10,'Helvetica-Bold',a,True)
def numbers(data):
    rule(292);rule(385)
    for i,(name,value) in enumerate(data):
        x=43+i*165
        if i:rect(x-15,311,.9,53,line)
        txt(x,337,value,24,'Helvetica-Bold',a)
        txt(x,362,name,12,'zh',dim)
def ask(y,title,sub):
    rect(37,y,486,77,tint,7)
    txt(54,y+24,title,12,'zb',a)
    txt(54,y+51,sub,13,'zh',ink)
for i in [0,1]:
    if i==0:
        name='xi'; a='#4551ba'; tint='#eff1fc'; source='Xi et al.    /    Andrology    /    2026';doi='10.1111/andr.70114';pmid='40916621'
        title='用机器学习预测显微取精结局'
    else:
        name='zheng'; a='#137669'; tint='#eaf6f2'; source='Zheng et al.    /    Reproductive Sciences    /    2024';doi='10.1007/s43032-023-01362-1';pmid='37749447'
        title='从术前激素到取精结局预测'
    F=canvas.Canvas(name+'.pdf',pagesize=(W,H),invariant=1)
    F.setTitle(title);F.setAuthor('PaperMind')
    top(1,title)
    txt(37,157,('Preoperative prediction of sperm retrieval across centers' if i==0 else 'A hormone-based model and a prospective validation cohort'),13,'Times-Italic',dim)
    if not i:
        block(202,'01','研究问题',['对于准备接受显微取精术（micro-TESE）的非梗阻性无精子症（NOA）','患者，能否根据术前资料预测能否取到精子？'])
        numbers([('纳入患者（人）','> 2,800'),('参评模型（种）','8'),('外部验证 AUC','0.8301')])
        block(426,'02','研究设计',['研究汇集多个中心的病例，比较八种机器学习模型。作者选择了','XGBoost，并分别报告内部验证和外部验证的区分度。'])
        block(527,'03','读结果时要区分的数据集',['摘要报告的最高平均 AUC 为 0.9183。内部验证 AUC 为 0.8469，','外部验证 AUC 为 0.8301。记录数值时，应把它与对应的数据集写在一起。'])
        txt(37,636,'精读线索    /    下一页对照三个 AUC，思考哪个更贴近你的研究问题。',12,'zb',a)
    else:
        block(202,'01','研究问题',['在特发性非梗阻性无精子症（iNOA）人群中，研究者评估术前血清激素','与显微取精结局的关系，并检验模型在后续患者中的表现。'])
        numbers([('回顾性建模（人）','261'),('前瞻性验证（人）','48'),('验证中判断正确','41 / 48')])
        block(426,'02','研究设计',['研究者使用同一中心的回顾性资料建立 Logistic 回归模型，考察抗缪勒管','激素（AMH）等信息。之后又在同一中心前瞻性纳入患者进行验证。'])
        block(527,'03','读结果时要区分的指标',['摘要报告模型 AUC 为 0.811，敏感度为 0.870，特异度为 0.705。后续','前瞻性队列中，模型对 48 人中的 41 人判断正确，准确率为 85.42%。'])
        txt(37,636,'精读线索    /    下一页对照准确率和 AUC，思考如何摘录验证结果。',12,'zb',a)
    F.showPage()
    top(2,'怎样读懂这组验证结果？' if not i else '同一中心的后续患者能说明什么？')
    txt(37,157,'Critical reading   /   Questions to bring back to the full text',13,'Times-Italic',dim)
    if not i:
        block(205,'01','定位证据   /   Validation',['The external cohort yielded an AUC of 0.8301 for XGBoost.','以上是对摘要的英文转述。请核对原文中外部中心、时间范围与纳入标准。'])
        block(308,'02','评估可迁移性',['外部验证可以观察模型换到另一批患者后的表现。只看 AUC，仍不知道','模型给出的概率与实际发生比例是否接近。还可以回原文查找校准图。'])
        block(410,'03','写进自己的文献表',['把建模、内部验证和外部验证分栏，给每个数值都加上人群标签。摘要未','明确的信息先标为“待查全文”，不要把总样本量抄成外部验证人数。'])
        ask(512,'自测   /   用一句话回答','如果导师问模型在外部队列的表现，你会选哪一个 AUC？为什么？')
    else:
        block(205,'01','定位证据   /   Prospective validation',['The model identified 41 of 48 outcomes correctly at the same center.','以上是对摘要的英文转述。这里考察的是同一中心较晚纳入的一组患者。'])
        block(308,'02','辨认指标',['准确率取决于分类规则和样本构成。AUC 衡量模型区分两类结局的能力。','不要把 85.42% 写成验证集的 AUC，也不要将其当作手术成功率。'])
        block(410,'03','写进自己的文献表',['给人群加上“特发性”这个限定，记录各队列的来源与人数。若要判断','模型跨中心表现如何，需另查跨中心验证证据。'])
        ask(512,'自测   /   用一句话回答','若要与另一篇研究的外部验证 AUC 比较，还需要哪些同口径信息？')
    txt(37,632,'说明    /    基于公开摘要编写。精读提问为学习建议，请回到论文核实细节。',12,'zh',dim)
    F.showPage();F.save()
